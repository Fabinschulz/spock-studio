//! O shell do terminal herda o ambiente do aplicativo, menos o que parece segredo: um comando colado de um site não
//! encontra a chave de uma ferramenta esquecida numa variável. Quem precisa de credencial usa o login da própria
//! ferramenta (gh auth login, az login...), que guarda o segredo fora do ambiente.

const SECRET_MARKERS: &[&str] = &[
    "TOKEN",
    "SECRET",
    "PASSWORD",
    "PASSWD",
    "API_KEY",
    "APIKEY",
    "PRIVATE_KEY",
    "CREDENTIAL",
    "ACCESS_KEY",
    "CLIENT_KEY",
    "SESSION_KEY",
    "CONNECTION_STRING",
    // O .NET lê `ConnectionStrings__Default` do ambiente, sem sublinhado entre as palavras.
    "CONNECTIONSTRING",
];

pub fn is_secret(name: &str) -> bool {
    let upper = name.to_uppercase();
    SECRET_MARKERS.iter().any(|marker| upper.contains(marker))
}

pub fn shell_env(inherited: impl Iterator<Item = (String, String)>) -> Vec<(String, String)> {
    inherited
        .filter(|(name, _)| !is_secret(name) && name != "TERM" && name != "COLORTERM")
        .chain([
            ("TERM".to_string(), "xterm-256color".to_string()),
            ("COLORTERM".to_string(), "truecolor".to_string()),
        ])
        .collect()
}

/// Põe `dir` no começo do PATH do ambiente (no Windows o nome pode vir como `Path`); sem PATH, cria um só com ela.
pub fn prepend_path(
    mut env: Vec<(String, String)>,
    dir: &std::path::Path,
) -> Vec<(String, String)> {
    let same = |name: &str| {
        if cfg!(windows) {
            name.eq_ignore_ascii_case("PATH")
        } else {
            name == "PATH"
        }
    };
    match env.iter_mut().find(|(name, _)| same(name)) {
        Some((_, value)) => {
            let joined = std::env::split_paths(value.as_str()).collect::<Vec<_>>();
            let paths = std::iter::once(dir.to_path_buf()).chain(joined);
            if let Ok(updated) = std::env::join_paths(paths) {
                *value = updated.to_string_lossy().into_owned();
            }
        }
        None => env.push(("PATH".to_string(), dir.to_string_lossy().into_owned())),
    }
    env
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_pasta_do_agente_entra_no_comeco_do_path_sem_perder_o_resto() {
        let first = std::path::PathBuf::from("agente");
        let rest = std::env::join_paths(["um", "dois"]).unwrap();
        let name = if cfg!(windows) { "Path" } else { "PATH" };
        let env = vec![(name.to_string(), rest.to_string_lossy().into_owned())];

        let updated = prepend_path(env, &first);

        let parts: Vec<_> = std::env::split_paths(&updated[0].1).collect();
        assert_eq!(
            parts,
            ["agente", "um", "dois"].map(std::path::PathBuf::from)
        );
        assert_eq!(updated.len(), 1);
    }

    #[test]
    fn sem_path_no_ambiente_cria_um_so_com_a_pasta_do_agente() {
        let updated = prepend_path(Vec::new(), std::path::Path::new("agente"));

        assert_eq!(updated, [("PATH".to_string(), "agente".to_string())]);
    }

    fn names(vars: &[(&str, &str)]) -> Vec<String> {
        shell_env(vars.iter().map(|(k, v)| (k.to_string(), v.to_string())))
            .into_iter()
            .map(|(name, _)| name)
            .collect()
    }

    #[test]
    fn variaveis_com_cara_de_segredo_ficam_de_fora() {
        let kept = names(&[
            ("GITHUB_TOKEN", "x"),
            ("OPENAI_API_KEY", "x"),
            ("AWS_SECRET_ACCESS_KEY", "x"),
            ("DB_PASSWORD", "x"),
            ("Azure_Client_Secret", "x"),
            ("ConnectionStrings__Default", "x"),
            ("MY_CONNECTION_STRING", "x"),
        ]);

        assert_eq!(kept, ["TERM", "COLORTERM"]);
    }

    #[test]
    fn o_resto_do_ambiente_passa_para_as_ferramentas_funcionarem() {
        let kept = names(&[
            ("PATH", "C:\\bin"),
            ("SystemRoot", "C:\\Windows"),
            ("JAVA_HOME", "C:\\jdk"),
            ("NVM_HOME", "C:\\nvm"),
            ("USERPROFILE", "C:\\Users\\x"),
        ]);

        assert_eq!(
            kept,
            [
                "PATH",
                "SystemRoot",
                "JAVA_HOME",
                "NVM_HOME",
                "USERPROFILE",
                "TERM",
                "COLORTERM"
            ]
        );
    }

    #[test]
    fn o_tipo_de_terminal_e_sempre_o_que_a_tela_entende() {
        let env = shell_env([("TERM".to_string(), "dumb".to_string())].into_iter());

        assert_eq!(env.iter().filter(|(name, _)| name == "TERM").count(), 1);
        assert!(env.contains(&("TERM".to_string(), "xterm-256color".to_string())));
    }
}
