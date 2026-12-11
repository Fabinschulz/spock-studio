use tauri::ipc::Channel;
use tauri::State;

use crate::diagnostic_log::Diagnostics;
use crate::engine::Engine;
use crate::protocol::{method, HostError};
use crate::recents::Recents;
use std::path::PathBuf;

use crate::terminal::{
    missing_from_path, plan_agent, Activity, ActivitySink, AgentLaunch, ChannelSink, TerminalEvent,
    TerminalOpened, Terminals,
};

/// Como em `open_recent_project`, a UI manda o id do recente e o host resolve a pasta: o terminal só abre num projeto
/// que passou pelo diálogo nativo. Com `agent`, o terminal abre na pasta do ambiente isolado da tarefa (o motor diz qual)
/// e o Spock digita o comando do agente; o projeto precisa continuar sendo um recente.
#[tauri::command]
#[allow(clippy::too_many_arguments)]
pub async fn terminal_open(
    recent_id: String,
    cols: u16,
    rows: u16,
    agent: Option<AgentLaunch>,
    on_event: Channel<TerminalEvent>,
    recents: State<'_, Recents>,
    terminals: State<'_, Terminals>,
    diagnostics: State<'_, Diagnostics>,
    engine: State<'_, Engine>,
) -> Result<TerminalOpened, HostError> {
    let project_dir =
        recents.existing_dir(&recent_id, "Abra o projeto de novo para usar o terminal.")?;
    let sink = ChannelSink::new(on_event, diagnostics.inner().clone());
    let Some(agent) = agent else {
        return terminals.open(&project_dir, cols, rows, sink);
    };

    // Comando `async`: bloquear aqui com `block_on` derruba o host ("Cannot start a runtime from within a runtime").
    let environment = engine
        .request(
            method::TASK_ENVIRONMENT_STATUS,
            serde_json::json!({ "projectId": agent.project_id, "branch": agent.branch }),
        )
        .await?;
    let start = plan_agent(&environment, &agent.agent_id, |path| path.exists())?;
    let agent_dir = missing_from_path(
        start.binary,
        &std::env::var_os("PATH").unwrap_or_default(),
        std::env::var_os("LOCALAPPDATA")
            .map(PathBuf::from)
            .as_deref(),
    );
    let activity = Activity::default();
    let opened = terminals.open_with(
        &start.folder,
        cols,
        rows,
        agent_dir.as_deref(),
        ActivitySink::wrap(sink, activity.clone()),
    )?;
    terminals.type_when_quiet(opened.session_id.clone(), start.line, activity);
    Ok(opened)
}

// Os três abaixo são `async`: síncronos, rodavam na thread principal, e o `taskkill` do fechar ou um PTY que não
// lê congelavam a janela.
#[tauri::command(async)]
pub fn terminal_write(
    session_id: String,
    data: String,
    terminals: State<'_, Terminals>,
) -> Result<(), HostError> {
    terminals.write(&session_id, &data)
}

#[tauri::command(async)]
pub fn terminal_resize(
    session_id: String,
    cols: u16,
    rows: u16,
    terminals: State<'_, Terminals>,
) -> Result<(), HostError> {
    terminals.resize(&session_id, cols, rows)
}

#[tauri::command(async)]
pub fn terminal_close(
    session_id: String,
    terminals: State<'_, Terminals>,
) -> Result<(), HostError> {
    terminals.close(&session_id)
}
