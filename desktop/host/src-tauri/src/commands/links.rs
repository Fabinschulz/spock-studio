//! Abrir uma página no navegador padrão. Só abre endereços de uma lista curta: a UI nunca manda o host abrir um endereço qualquer.

use tauri::AppHandle;
use tauri_plugin_shell::ShellExt;

/// As páginas onde a pessoa cria as credenciais que o Spock Studio pede, a de download do motor de modelos locais e a de
/// autorização da Atlassian (o login com a conta abre no navegador do sistema, nunca numa janela do aplicativo). Também as
/// páginas de login por código dos provedores de nuvem (o Spock roda o CLI e mostra o código; a pessoa o confirma na página).
const ALLOWED_HOSTS: &[&str] = &[
    "github.com",
    "docs.github.com",
    "id.atlassian.com",
    "auth.atlassian.com",
    "support.atlassian.com",
    "ollama.com",
    "signin.aws.amazon.com",
    "microsoft.com",
    "login.microsoftonline.com",
    "accounts.google.com",
];

/// Domínios que a própria AWS delega por cliente ou por região: o portal do IAM Identity Center (`<id>.awsapps.com`) e a
/// página de login do AWS CLI (`<região>.signin.aws`). Só o que está abaixo do domínio, nunca um nome que apenas termina igual.
const ALLOWED_SUFFIXES: &[&str] = &[".awsapps.com", ".signin.aws"];

/// A página de código do IAM Identity Center: `device.sso.<região>.amazonaws.com`.
fn is_aws_device_page(host: &str) -> bool {
    let Some(region) = host
        .strip_prefix("device.sso.")
        .and_then(|rest| rest.strip_suffix(".amazonaws.com"))
    else {
        return false;
    };
    !region.is_empty()
        && region
            .chars()
            .all(|c| c.is_ascii_lowercase() || c.is_ascii_digit() || c == '-')
}

fn host_allowed(host: &str) -> bool {
    let host = host.to_ascii_lowercase();
    ALLOWED_HOSTS.contains(&host.as_str())
        || ALLOWED_SUFFIXES
            .iter()
            .any(|suffix| host.len() > suffix.len() && host.ends_with(suffix))
        || is_aws_device_page(&host)
}

/// Só `https`, sem usuário, sem porta e com um host da lista.
fn is_allowed(url: &str) -> bool {
    let Some(rest) = url.strip_prefix("https://") else {
        return false;
    };
    let authority = rest.split(['/', '?', '#']).next().unwrap_or("");
    if authority.contains('@') || authority.contains(':') {
        return false;
    }
    host_allowed(authority) && !url.chars().any(char::is_control)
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
    fn aceita_as_paginas_de_login_por_codigo_da_nuvem() {
        // O que o `aws sso login --use-device-code --no-browser` imprime, nos três jeitos que a AWS já usou.
        assert!(is_allowed(
            "https://us-east-1.signin.aws/platform/authorize?request_uri=urn%3Aietf%3Aparams%3Aoauth%3Arequest_uri%3Aexemplo&identitystore_id=d-0000000000"
        ));
        assert!(is_allowed(
            "https://device.sso.sa-east-1.amazonaws.com/?user_code=ABCD-EFGH"
        ));
        assert!(is_allowed("https://empresa.awsapps.com/start/#/device"));
        // O `az login --use-device-code` e o login do Google.
        assert!(is_allowed("https://microsoft.com/devicelogin"));
        assert!(is_allowed(
            "https://login.microsoftonline.com/common/oauth2/deviceauth"
        ));
        assert!(is_allowed(
            "https://accounts.google.com/o/oauth2/auth?client_id=x"
        ));
    }

    #[test]
    fn recusa_o_que_so_parece_pagina_de_login_da_nuvem() {
        assert!(!is_allowed("https://signin.aws.evil.example/"));
        assert!(!is_allowed("https://evilsignin.aws/"));
        assert!(!is_allowed("https://awsapps.com/start"));
        assert!(!is_allowed("https://evil.awsapps.com.evil.example/start"));
        assert!(!is_allowed("https://device.sso..amazonaws.com/"));
        assert!(!is_allowed(
            "https://device.sso.sa-east-1.amazonaws.com.evil.example/"
        ));
        assert!(!is_allowed("https://device.sso.sa_east_1.amazonaws.com/"));
        assert!(!is_allowed("https://sso.sa-east-1.amazonaws.com/"));
        assert!(!is_allowed(
            "https://microsoft.com.evil.example/devicelogin"
        ));
        assert!(!is_allowed("http://microsoft.com/devicelogin"));
        assert!(!is_allowed("https://accounts.google.com@evil.example/"));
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
