//! Abrir o terminal já com o agente de uma tarefa: pergunta ao motor onde está o ambiente, confere o executável e digita a
//! linha quando o shell fica quieto. O comando do Tauri só resolve o recente e escolhe entre abrir um shell ou chamar isto.

use std::path::PathBuf;
use std::sync::Arc;

use super::{
    missing_from_path, plan_agent, Activity, ActivitySink, AgentLaunch, TerminalOpened,
    TerminalSink, Terminals,
};
use crate::engine::Engine;
use crate::protocol::{method, HostError};

/// `async` de propósito: bloquear aqui com `block_on` derruba o host ("Cannot start a runtime from within a runtime").
pub async fn launch_agent(
    engine: &Engine,
    terminals: &Terminals,
    agent: AgentLaunch,
    cols: u16,
    rows: u16,
    sink: Arc<dyn TerminalSink>,
) -> Result<TerminalOpened, HostError> {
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
