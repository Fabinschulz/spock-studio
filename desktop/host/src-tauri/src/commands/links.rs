//! Abrir uma página no navegador padrão. Só abre endereços de uma lista curta: a UI nunca manda o host abrir um endereço qualquer.

use tauri::AppHandle;
use tauri_plugin_shell::ShellExt;

/// As páginas onde a pessoa cria as credenciais que o Spock Studio pede, a de download do motor de modelos locais e a de
/// autorização da Atlassian (o login com a conta abre no navegador do sistema, nunca numa janela do aplicativo).
const ALLOWED_HOSTS: &[&str] = &[
    "github.com",
    "docs.github.com",
    "id.atlassian.com",
    "auth.atlassian.com",
    "support.atlassian.com",
    "ollama.com",
];

/// Só `https`, sem usuário, sem porta e com um host da lista.
fn is_allowed(url: &str) -> bool {
    let Some(rest) = url.strip_prefix("https://") else {
        return false;
    };
    let authority = rest.split(['/', '?', '#']).next().unwrap_or("");
    if authority.contains('@') || authority.contains(':') {
        return false;
    }
    ALLOWED_HOSTS.contains(&authority.to_ascii_lowercase().as_str())
        && !url.chars().any(char::is_control)
}

#[tauri::command]
pub fn open_external_link(app: AppHandle, url: String) -> Result<(), String> {
    if !is_allowed(&url) {
        return Err(
            "Este endereço não está na lista de páginas que o Spock Studio abre.".to_string(),
        );
    }
    #[allow(deprecated)]
    app.shell()
        .open(url, None)
        .map_err(|error| error.to_string())
}

#[cfg(test)]
mod tests {
    use super::is_allowed;

    #[test]
    fn aceita_as_paginas_de_credencial() {
        assert!(is_allowed(
            "https://github.com/settings/personal-access-tokens/new"
        ));
        assert!(is_allowed(
            "https://id.atlassian.com/manage-profile/security/api-tokens"
        ));
        assert!(is_allowed("https://ollama.com/download"));
    }

    #[test]
    fn aceita_a_pagina_de_autorizacao_da_atlassian_com_a_consulta() {
        assert!(is_allowed(
            "https://auth.atlassian.com/authorize?response_type=code&client_id=x&redirect_uri=http%3A%2F%2F127.0.0.1%3A5000%2Fcallback&state=s"
        ));
        assert!(!is_allowed(
            "https://auth.atlassian.com.evil.example/authorize"
        ));
        assert!(!is_allowed("http://auth.atlassian.com/authorize"));
    }

    #[test]
    fn recusa_o_que_nao_e_da_lista() {
        assert!(!is_allowed("http://github.com/settings"));
        assert!(!is_allowed("https://evil.example/github.com"));
        assert!(!is_allowed("https://github.com.evil.example/"));
        assert!(!is_allowed("https://github.com@evil.example/"));
        assert!(!is_allowed("https://github.com:8443/"));
        assert!(!is_allowed("file:///C:/Windows/System32/calc.exe"));
        assert!(!is_allowed("javascript:alert(1)"));
        assert!(!is_allowed("https://github.com/\nx"));
    }
}
