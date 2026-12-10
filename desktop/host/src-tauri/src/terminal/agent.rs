//! Abrir o agente no ambiente isolado de uma tarefa. O host não recebe caminho da tela: o motor diz onde está a worktree
//! e o pedido guardado ao lado dela, e a tela só escolhe entre os agentes que o host conhece. O Spock digita no shell a
//! mesma linha que a pessoa digitaria; o que o agente pode fazer segue as permissões da própria ferramenta.

use std::path::{Path, PathBuf};

use serde::Deserialize;

use crate::protocol::{error_code, HostError};

/// O nome do arquivo do pedido, que o motor grava ao lado da worktree (`TaskEnvironmentService`).
const BRIEF_FILE: &str = "pedido-ao-agente.md";

/// O que a tela pede: qual tarefa (projeto do motor e branch) e qual agente. Nenhum caminho.
#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AgentLaunch {
    pub project_id: String,
    pub branch: String,
    pub agent_id: String,
}

/// Onde o agente roda e o que se digita para iniciá-lo.
#[derive(Debug, PartialEq)]
pub struct AgentStart {
    pub folder: PathBuf,
    pub line: String,
    /// O executável que a linha chama, para o host conferir se o shell o acha.
    pub binary: &'static str,
}

/// Só agentes com início interativo conhecido.
fn binary_of(agent_id: &str) -> Option<&'static str> {
    match agent_id {
        "claude-code" => Some("claude"),
        "codex" => Some("codex"),
        "cursor" => Some("cursor-agent"),
        _ => None,
    }
}

/// O prompt é uma frase fixa, sem texto da tarefa, então nada que a pessoa ou o Jira escreveu chega ao shell. O pedido é
/// lido pelo agente, a partir da pasta do ambiente (`..`).
fn command_line(agent_id: &str) -> Option<String> {
    let binary = binary_of(agent_id)?;
    Some(format!(
        "{binary} \"Leia o arquivo ../{BRIEF_FILE} e execute o que ele pede.\"\r"
    ))
}

fn unavailable(message: &str) -> HostError {
    HostError::new(error_code::PATH_NOT_FOUND, message)
}

/// `environment` é a resposta de `taskenv.status` do motor. A pasta precisa existir e o pedido precisa estar ao lado dela;
/// sem isso o agente abriria no lugar errado ou sem o que fazer.
pub fn plan(
    environment: &serde_json::Value,
    agent_id: &str,
    exists: impl Fn(&Path) -> bool,
) -> Result<AgentStart, HostError> {
    let line = command_line(agent_id).ok_or_else(|| {
        HostError::new(
            error_code::INVALID_PARAMS,
            "Este agente não pode ser aberto pelo Spock.",
        )
    })?;
    let environment = environment.get("environment").unwrap_or(environment);
    let text = |field: &str| environment.get(field).and_then(|value| value.as_str());
    if text("state") != Some("ready") {
        return Err(unavailable(
            "O ambiente desta tarefa não está pronto. Prepare o ambiente antes de abrir o agente.",
        ));
    }
    let (Some(worktree), Some(brief)) = (text("worktreePath"), text("briefPath")) else {
        return Err(unavailable(
            "O ambiente desta tarefa não está pronto. Prepare o ambiente antes de abrir o agente.",
        ));
    };
    let (worktree, brief) = (PathBuf::from(worktree), PathBuf::from(brief));
    let beside = brief.parent().is_some() && brief.parent() == worktree.parent();
    if !beside || brief.file_name().and_then(|name| name.to_str()) != Some(BRIEF_FILE) {
        return Err(unavailable(
            "O pedido guardado não está ao lado do ambiente. Prepare o ambiente de novo.",
        ));
    }
    if !exists(&worktree) {
        return Err(unavailable(
            "A pasta do ambiente não existe mais. Prepare o ambiente de novo.",
        ));
    }
    if !exists(&brief) {
        return Err(unavailable(
            "O pedido guardado do ambiente não está mais lá. Prepare o ambiente de novo.",
        ));
    }
    Ok(AgentStart {
        folder: worktree,
        line,
        binary: binary_of(agent_id).unwrap_or_default(),
    })
}

#[cfg(test)]
mod tests {
    use super::*;
    use serde_json::json;

    fn ready() -> serde_json::Value {
        json!({ "environment": {
            "state": "ready",
            "worktreePath": "D:/dados/tasks/app-1-ab12cd/worktree",
            "briefPath": "D:/dados/tasks/app-1-ab12cd/pedido-ao-agente.md",
        }})
    }

    #[test]
    fn a_linha_digitada_e_uma_frase_fixa_com_o_binario_do_agente() {
        assert_eq!(
            command_line("claude-code").unwrap(),
            "claude \"Leia o arquivo ../pedido-ao-agente.md e execute o que ele pede.\"\r"
        );
        assert!(command_line("codex").unwrap().starts_with("codex \""));
        assert!(command_line("cursor")
            .unwrap()
            .starts_with("cursor-agent \""));
    }

    #[test]
    fn agente_desconhecido_ou_com_texto_de_shell_e_recusado() {
        for id in ["", "gemini", "claude; rm -rf /", "claude-code && dir"] {
            assert!(command_line(id).is_none(), "{id}");
        }
        let error = plan(&ready(), "bash", |_| true).unwrap_err();
        assert_eq!(error.code, error_code::INVALID_PARAMS);
    }

    #[test]
    fn o_agente_abre_na_pasta_que_o_motor_informou() {
        let start = plan(&ready(), "claude-code", |_| true).unwrap();

        assert_eq!(
            start.folder,
            PathBuf::from("D:/dados/tasks/app-1-ab12cd/worktree")
        );
        assert!(start.line.starts_with("claude "));
    }

    #[test]
    fn sem_ambiente_pronto_nao_ha_o_que_abrir() {
        for environment in [
            json!({ "environment": { "state": "absent", "worktreePath": null, "briefPath": null }}),
            json!({ "environment": { "state": "ready", "worktreePath": null, "briefPath": null }}),
            json!({}),
        ] {
            let error = plan(&environment, "codex", |_| true).unwrap_err();
            assert_eq!(error.code, error_code::PATH_NOT_FOUND);
        }
    }

    #[test]
    fn pasta_ou_pedido_que_sumiram_sao_ditos_antes_de_abrir() {
        let gone = |name: &'static str| move |path: &Path| !path.ends_with(name);

        let folder = plan(&ready(), "codex", gone("worktree")).unwrap_err();
        let brief = plan(&ready(), "codex", gone("pedido-ao-agente.md")).unwrap_err();

        assert!(folder.message.contains("pasta do ambiente"));
        assert!(brief.message.contains("pedido guardado"));
    }

    #[test]
    fn um_pedido_que_nao_esta_ao_lado_da_pasta_e_recusado() {
        let elsewhere = json!({ "environment": {
            "state": "ready",
            "worktreePath": "D:/dados/tasks/app-1-ab12cd/worktree",
            "briefPath": "D:/outro/pedido-ao-agente.md",
        }});
        let renamed = json!({ "environment": {
            "state": "ready",
            "worktreePath": "D:/dados/tasks/app-1-ab12cd/worktree",
            "briefPath": "D:/dados/tasks/app-1-ab12cd/outro.md",
        }});

        assert!(plan(&elsewhere, "codex", |_| true).is_err());
        assert!(plan(&renamed, "codex", |_| true).is_err());
    }
}
