//! Avisos do sistema operacional a partir de eventos do motor. O texto é fixo e genérico de propósito: nada do
//! projeto, do pedido nem de arquivo sai do aplicativo para a central de notificações. As preferências vivem no
//! motor (`settings.notifications.*`); o host só guarda uma cópia em memória.

use std::collections::HashSet;
use std::sync::Mutex;

use serde_json::Value;
use tauri::{AppHandle, Manager, Runtime, WebviewWindow};
use tauri_plugin_notification::NotificationExt;

use crate::diagnostic_log::Diagnostics;
use crate::lock;

const TITLE: &str = "Spock Studio";
const BODY_APPROVAL: &str = "Uma execução está esperando a sua aprovação.";
const BODY_ROUTINE_FAILED: &str = "Uma rotina terminou com falha.";
const BODY_SYNC_FINISHED: &str = "Uma sincronização foi concluída.";
const MAIN_WINDOW: &str = "main";

/// Preferências espelhadas do motor. Os padrões batem com `NotificationPreferences` no C#.
#[derive(Debug, Clone, Copy)]
pub struct NotificationPrefs {
    pub approval: bool,
    pub routine_failed: bool,
    pub sync_finished: bool,
}

impl Default for NotificationPrefs {
    fn default() -> Self {
        Self {
            approval: true,
            routine_failed: true,
            sync_finished: false,
        }
    }
}

impl NotificationPrefs {
    pub fn from_engine(value: &Value) -> Self {
        Self {
            approval: value
                .get("approval")
                .and_then(Value::as_bool)
                .unwrap_or(true),
            routine_failed: value
                .get("routineFailed")
                .and_then(Value::as_bool)
                .unwrap_or(true),
            sync_finished: value
                .get("syncFinished")
                .and_then(Value::as_bool)
                .unwrap_or(false),
        }
    }
}

/// Quais execuções já foram avisadas, para não repetir a mesma pausa, falha ou sincronização.
#[derive(Default)]
pub struct ApprovalNotice {
    paused: Mutex<HashSet<String>>,
    routine_failed: Mutex<HashSet<String>>,
    sync_finished: Mutex<HashSet<String>>,
    prefs: Mutex<NotificationPrefs>,
}

impl ApprovalNotice {
    pub fn apply_prefs(&self, prefs: NotificationPrefs) {
        *lock(&self.prefs) = prefs;
    }

    /// Decide se o evento pede um aviso e devolve o texto genérico correspondente.
    fn decide(&self, event: &Value, window_attended: bool) -> Option<&'static str> {
        let prefs = *lock(&self.prefs);
        match notice_kind(event) {
            Some(NoticeKind::Approval { run_id }) => {
                let mut paused = lock(&self.paused);
                let first = paused.insert(run_id.to_owned());
                if first && prefs.approval && !window_attended {
                    Some(BODY_APPROVAL)
                } else {
                    None
                }
            }
            Some(NoticeKind::RunResumed { run_id }) => {
                lock(&self.paused).remove(run_id);
                None
            }
            Some(NoticeKind::RoutineFailed { run_id }) => {
                lock(&self.paused).remove(run_id);
                let mut seen = lock(&self.routine_failed);
                let first = seen.insert(run_id.to_owned());
                if first && prefs.routine_failed && !window_attended {
                    Some(BODY_ROUTINE_FAILED)
                } else {
                    None
                }
            }
            Some(NoticeKind::SyncFinished { run_id }) => {
                let mut seen = lock(&self.sync_finished);
                let first = seen.insert(run_id.to_owned());
                if first && prefs.sync_finished && !window_attended {
                    Some(BODY_SYNC_FINISHED)
                } else {
                    None
                }
            }
            None => None,
        }
    }
}

enum NoticeKind<'a> {
    Approval { run_id: &'a str },
    RunResumed { run_id: &'a str },
    RoutineFailed { run_id: &'a str },
    SyncFinished { run_id: &'a str },
}

fn notice_kind(event: &Value) -> Option<NoticeKind<'_>> {
    let run_id = event.get("runId").and_then(Value::as_str)?;
    let data = event.get("data")?;
    match event.get("type").and_then(Value::as_str)? {
        "run.state" if data.get("state").and_then(Value::as_str) == Some("awaiting_approval") => {
            Some(NoticeKind::Approval { run_id })
        }
        "run.state" => Some(NoticeKind::RunResumed { run_id }),
        "run.completed"
            if data.get("state").and_then(Value::as_str) == Some("failed")
                && data.get("kind").and_then(Value::as_str) == Some("routine") =>
        {
            Some(NoticeKind::RoutineFailed { run_id })
        }
        "run.completed" => Some(NoticeKind::RunResumed { run_id }),
        "sync.finished"
            if matches!(
                data.get("status").and_then(Value::as_str),
                Some("succeeded" | "partial")
            ) =>
        {
            Some(NoticeKind::SyncFinished { run_id })
        }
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
    let Some(body) = notice.decide(event, attended) else {
        return;
    };
    // Sem som próprio: o aviso é para a pessoa ver quando voltar, não para chamar a atenção.
    if let Err(error) = app.notification().builder().title(TITLE).body(body).show() {
        if let Some(diagnostics) = app.try_state::<Diagnostics>() {
            diagnostics.host(&format!(
                "não foi possível mostrar o aviso do sistema: {error}"
            ));
        }
    }
}

/// Atualiza a cópia em memória das preferências a partir da resposta do motor.
pub fn apply_prefs(app: &AppHandle, value: &Value) {
    if let Some(notice) = app.try_state::<ApprovalNotice>() {
        notice.apply_prefs(NotificationPrefs::from_engine(value));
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

    fn completed(run_id: &str, state: &str, kind: Option<&str>) -> Value {
        let mut data = json!({ "state": state });
        if let Some(kind) = kind {
            data["kind"] = json!(kind);
        }
        json!({ "v": 1, "kind": "event", "runId": run_id, "type": "run.completed", "seq": 4, "data": data })
    }

    fn sync_finished(run_id: &str, status: &str) -> Value {
        json!({
            "v": 1,
            "kind": "event",
            "runId": run_id,
            "type": "sync.finished",
            "seq": 2,
            "data": { "status": status, "projectId": "p", "integrationId": "i" }
        })
    }

    #[test]
    fn avisa_quando_a_execucao_passa_a_esperar_e_a_janela_nao_esta_a_vista() {
        let notice = ApprovalNotice::default();
        assert_eq!(
            notice.decide(&state("r1", "awaiting_approval"), false),
            Some(BODY_APPROVAL)
        );
    }

    #[test]
    fn nao_avisa_com_a_janela_a_vista() {
        let notice = ApprovalNotice::default();
        assert_eq!(notice.decide(&state("r1", "awaiting_approval"), true), None);
    }

    #[test]
    fn com_a_janela_a_vista_a_pausa_ja_conta_como_vista() {
        let notice = ApprovalNotice::default();
        assert_eq!(notice.decide(&state("r1", "awaiting_approval"), true), None);
        assert_eq!(
            notice.decide(&state("r1", "awaiting_approval"), false),
            None
        );
    }

    #[test]
    fn nao_avisa_aprovacao_com_preferencia_desligada() {
        let notice = ApprovalNotice::default();
        notice.apply_prefs(NotificationPrefs {
            approval: false,
            ..NotificationPrefs::default()
        });
        assert_eq!(
            notice.decide(&state("r1", "awaiting_approval"), false),
            None
        );
    }

    #[test]
    fn nao_avisa_em_outros_estados_nem_em_outros_eventos() {
        let notice = ApprovalNotice::default();
        assert_eq!(notice.decide(&state("r1", "running"), false), None);
        assert_eq!(notice.decide(&state("r1", "completed"), false), None);
        let approval_required = json!({ "kind": "event", "runId": "r1", "type": "approval.required", "seq": 4, "data": {} });
        assert_eq!(notice.decide(&approval_required, false), None);
        assert_eq!(
            notice.decide(&json!({ "runId": "r1", "type": "run.state" }), false),
            None
        );
        assert_eq!(
            notice.decide(
                &json!({ "type": "run.state", "data": { "state": "awaiting_approval" } }),
                false
            ),
            None
        );
    }

    #[test]
    fn nao_repete_o_aviso_da_mesma_pausa() {
        let notice = ApprovalNotice::default();
        assert_eq!(
            notice.decide(&state("r1", "awaiting_approval"), false),
            Some(BODY_APPROVAL)
        );
        assert_eq!(
            notice.decide(&state("r1", "awaiting_approval"), false),
            None
        );
    }

    #[test]
    fn cada_execucao_tem_o_seu_aviso() {
        let notice = ApprovalNotice::default();
        assert_eq!(
            notice.decide(&state("r1", "awaiting_approval"), false),
            Some(BODY_APPROVAL)
        );
        assert_eq!(
            notice.decide(&state("r2", "awaiting_approval"), false),
            Some(BODY_APPROVAL)
        );
    }

    #[test]
    fn uma_nova_pausa_depois_de_a_execucao_seguir_avisa_de_novo() {
        let notice = ApprovalNotice::default();
        assert_eq!(
            notice.decide(&state("r1", "awaiting_approval"), false),
            Some(BODY_APPROVAL)
        );
        assert_eq!(notice.decide(&state("r1", "running"), false), None);
        assert_eq!(
            notice.decide(&state("r1", "awaiting_approval"), false),
            Some(BODY_APPROVAL)
        );
    }

    #[test]
    fn o_fim_da_execucao_libera_o_aviso_dela() {
        let notice = ApprovalNotice::default();
        assert_eq!(
            notice.decide(&state("r1", "awaiting_approval"), false),
            Some(BODY_APPROVAL)
        );
        assert_eq!(
            notice.decide(&completed("r1", "cancelled", None), false),
            None
        );
        assert_eq!(
            notice.decide(&state("r1", "awaiting_approval"), false),
            Some(BODY_APPROVAL)
        );
    }

    #[test]
    fn avisa_falha_de_rotina_quando_preferencia_ligada() {
        let notice = ApprovalNotice::default();
        assert_eq!(
            notice.decide(&completed("r1", "failed", Some("routine")), false),
            Some(BODY_ROUTINE_FAILED)
        );
        assert_eq!(
            notice.decide(&completed("r1", "failed", Some("routine")), false),
            None
        );
        assert_eq!(
            notice.decide(&completed("r2", "failed", Some("workflow")), false),
            None
        );
    }

    #[test]
    fn nao_avisa_falha_de_rotina_com_preferencia_desligada() {
        let notice = ApprovalNotice::default();
        notice.apply_prefs(NotificationPrefs {
            routine_failed: false,
            ..NotificationPrefs::default()
        });
        assert_eq!(
            notice.decide(&completed("r1", "failed", Some("routine")), false),
            None
        );
    }

    #[test]
    fn avisa_sincronizacao_concluida_quando_preferencia_ligada() {
        let notice = ApprovalNotice::default();
        notice.apply_prefs(NotificationPrefs {
            sync_finished: true,
            ..NotificationPrefs::default()
        });
        assert_eq!(
            notice.decide(&sync_finished("s1", "succeeded"), false),
            Some(BODY_SYNC_FINISHED)
        );
        assert_eq!(
            notice.decide(&sync_finished("s1", "succeeded"), false),
            None
        );
        assert_eq!(
            notice.decide(&sync_finished("s2", "partial"), false),
            Some(BODY_SYNC_FINISHED)
        );
        assert_eq!(notice.decide(&sync_finished("s3", "failed"), false), None);
    }

    #[test]
    fn sincronizacao_fica_desligada_por_padrao() {
        let notice = ApprovalNotice::default();
        assert_eq!(
            notice.decide(&sync_finished("s1", "succeeded"), false),
            None
        );
    }
}
