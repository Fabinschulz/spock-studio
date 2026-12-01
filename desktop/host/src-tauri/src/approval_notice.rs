//! Avisa pelo sistema quando uma execução passa a esperar a aprovação e a pessoa não está olhando para a janela. O texto é
//! fixo e genérico de propósito: nada do projeto, do pedido nem de arquivo sai do aplicativo para a central de notificações.

use std::collections::HashSet;
use std::sync::Mutex;

use serde_json::Value;
use tauri::{AppHandle, Manager, Runtime, WebviewWindow};
use tauri_plugin_notification::NotificationExt;

use crate::diagnostic_log::Diagnostics;
use crate::lock;

const TITLE: &str = "Spock Studio";
const BODY: &str = "Uma execução está esperando a sua aprovação.";
const MAIN_WINDOW: &str = "main";

/// Quais execuções já foram vistas esperando aprovação, para avisar uma vez por pausa e não a cada evento repetido.
#[derive(Default)]
pub struct ApprovalNotice {
    paused: Mutex<HashSet<String>>,
}

impl ApprovalNotice {
    /// Olha um evento do motor e diz se ele pede o aviso. A primeira pausa de uma execução é decidida uma só vez (com a
    /// janela à vista, a pessoa já a viu); qualquer outro estado da execução libera a próxima pausa.
    fn should_notify(&self, event: &Value, window_attended: bool) -> bool {
        let Some(run_id) = event.get("runId").and_then(Value::as_str) else {
            return false;
        };
        let mut paused = lock(&self.paused);
        match run_state(event) {
            Some(RunState::AwaitingApproval) => {
                paused.insert(run_id.to_owned()) && !window_attended
            }
            Some(RunState::Other) => {
                paused.remove(run_id);
                false
            }
            None => false,
        }
    }
}

enum RunState {
    AwaitingApproval,
    Other,
}

/// O que o evento diz sobre o estado da execução; eventos que não mudam o estado não dizem nada.
fn run_state(event: &Value) -> Option<RunState> {
    let data = event.get("data")?;
    match event.get("type").and_then(Value::as_str)? {
        "run.state" if data.get("state").and_then(Value::as_str) == Some("awaiting_approval") => {
            Some(RunState::AwaitingApproval)
        }
        "run.state" | "run.completed" => Some(RunState::Other),
        _ => None,
    }
}

/// A janela só está à vista quando tem o foco e não está minimizada.
fn is_attended<R: Runtime>(window: &WebviewWindow<R>) -> bool {
    window.is_focused().unwrap_or(false) && !window.is_minimized().unwrap_or(false)
}

/// Chamado a cada evento que o host repassa à interface.
pub fn on_engine_event(app: &AppHandle, event: &Value) {
    let Some(notice) = app.try_state::<ApprovalNotice>() else {
        return;
    };
    let attended = app
        .get_webview_window(MAIN_WINDOW)
        .is_some_and(|window| is_attended(&window));
    if !notice.should_notify(event, attended) {
        return;
    }
    // Sem som próprio: o aviso é para a pessoa ver quando voltar, não para chamar a atenção.
    if let Err(error) = app.notification().builder().title(TITLE).body(BODY).show() {
        if let Some(diagnostics) = app.try_state::<Diagnostics>() {
            diagnostics.host(&format!(
                "não foi possível mostrar o aviso de aprovação: {error}"
            ));
        }
    }
}

/// Um clique no aviso traz a janela principal à frente.
pub fn bring_window_forward_on_click(app: &AppHandle) {
    let handle = app.clone();
    let _ = app.notification().on_action(move |_| {
        if let Some(window) = handle.get_webview_window(MAIN_WINDOW) {
            let _ = window.unminimize();
            let _ = window.show();
            let _ = window.set_focus();
        }
    });
}

#[cfg(test)]
mod tests {
    use super::*;
    use serde_json::json;

    fn state(run_id: &str, state: &str) -> Value {
        json!({ "v": 1, "kind": "event", "runId": run_id, "type": "run.state", "seq": 3, "data": { "state": state } })
    }

    #[test]
    fn avisa_quando_a_execucao_passa_a_esperar_e_a_janela_nao_esta_a_vista() {
        let notice = ApprovalNotice::default();
        assert!(notice.should_notify(&state("r1", "awaiting_approval"), false));
    }

    #[test]
    fn nao_avisa_com_a_janela_a_vista() {
        let notice = ApprovalNotice::default();
        assert!(!notice.should_notify(&state("r1", "awaiting_approval"), true));
    }

    #[test]
    fn com_a_janela_a_vista_a_pausa_ja_conta_como_vista() {
        let notice = ApprovalNotice::default();
        assert!(!notice.should_notify(&state("r1", "awaiting_approval"), true));
        assert!(!notice.should_notify(&state("r1", "awaiting_approval"), false));
    }

    #[test]
    fn nao_avisa_em_outros_estados_nem_em_outros_eventos() {
        let notice = ApprovalNotice::default();
        assert!(!notice.should_notify(&state("r1", "running"), false));
        assert!(!notice.should_notify(&state("r1", "completed"), false));
        let approval_required = json!({ "kind": "event", "runId": "r1", "type": "approval.required", "seq": 4, "data": {} });
        assert!(!notice.should_notify(&approval_required, false));
        assert!(!notice.should_notify(&json!({ "runId": "r1", "type": "run.state" }), false));
        assert!(!notice.should_notify(
            &json!({ "type": "run.state", "data": { "state": "awaiting_approval" } }),
            false
        ));
    }

    #[test]
    fn nao_repete_o_aviso_da_mesma_pausa() {
        let notice = ApprovalNotice::default();
        assert!(notice.should_notify(&state("r1", "awaiting_approval"), false));
        assert!(!notice.should_notify(&state("r1", "awaiting_approval"), false));
    }

    #[test]
    fn cada_execucao_tem_o_seu_aviso() {
        let notice = ApprovalNotice::default();
        assert!(notice.should_notify(&state("r1", "awaiting_approval"), false));
        assert!(notice.should_notify(&state("r2", "awaiting_approval"), false));
    }

    #[test]
    fn uma_nova_pausa_depois_de_a_execucao_seguir_avisa_de_novo() {
        let notice = ApprovalNotice::default();
        assert!(notice.should_notify(&state("r1", "awaiting_approval"), false));
        assert!(!notice.should_notify(&state("r1", "running"), false));
        assert!(notice.should_notify(&state("r1", "awaiting_approval"), false));
    }

    #[test]
    fn o_fim_da_execucao_libera_o_aviso_dela() {
        let notice = ApprovalNotice::default();
        assert!(notice.should_notify(&state("r1", "awaiting_approval"), false));
        let completed =
            json!({ "runId": "r1", "type": "run.completed", "data": { "state": "cancelled" } });
        assert!(!notice.should_notify(&completed, false));
        assert!(notice.should_notify(&state("r1", "awaiting_approval"), false));
    }
}
