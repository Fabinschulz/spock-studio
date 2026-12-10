//! Onde está o executável de um agente que o terminal não acharia sozinho. O motor também enxerga o Claude Code que o app
//! do Claude traz e não põe no PATH (`ExecutableLocator`); sem este passo, o Spock diria que o agente está pronto e o
//! shell responderia "não reconhecido". Só entra no PATH da sessão do agente, e só quando o PATH da pessoa não resolve:
//! uma instalação dela sempre vence.

use std::ffi::OsStr;
use std::path::{Path, PathBuf};

const WINDOWS_EXTENSIONS: &[&str] = &[".exe", ".cmd", ".bat"];

fn extensions() -> &'static [&'static str] {
    if cfg!(windows) {
        WINDOWS_EXTENSIONS
    } else {
        &[""]
    }
}

fn exists_in(dir: &Path, binary: &str) -> bool {
    extensions()
        .iter()
        .any(|extension| dir.join(format!("{binary}{extension}")).is_file())
}

fn version_key(name: &str) -> Vec<u64> {
    name.split('.')
        .map(|part| part.parse().unwrap_or(0))
        .collect()
}

fn subdirectories(dir: &Path) -> Vec<PathBuf> {
    std::fs::read_dir(dir)
        .map(|entries| {
            entries
                .filter_map(Result::ok)
                .map(|entry| entry.path())
                .filter(|path| path.is_dir())
                .collect()
        })
        .unwrap_or_default()
}

/// `<LocalAppData>/Claude-Data/<pacote>/claude-code/<versão>/<hash>/`, da versão mais nova para a mais antiga.
fn bundled_claude_code(local_app_data: &Path) -> Vec<PathBuf> {
    let mut versions: Vec<PathBuf> = subdirectories(&local_app_data.join("Claude-Data"))
        .into_iter()
        .flat_map(|package| subdirectories(&package.join("claude-code")))
        .collect();
    versions.sort_by_key(|version| {
        std::cmp::Reverse(version_key(
            &version
                .file_name()
                .map(|name| name.to_string_lossy().into_owned())
                .unwrap_or_default(),
        ))
    });
    versions
        .into_iter()
        .flat_map(|version| subdirectories(&version))
        .collect()
}

/// A pasta a pôr no começo do PATH da sessão para o shell achar `binary`, ou `None` quando o PATH já resolve (ou quando
/// não há onde procurar além dele).
pub fn missing_from_path(
    binary: &str,
    path_var: &OsStr,
    local_app_data: Option<&Path>,
) -> Option<PathBuf> {
    if std::env::split_paths(path_var).any(|dir| exists_in(&dir, binary)) {
        return None;
    }
    if !cfg!(windows) || binary != "claude" {
        return None;
    }
    bundled_claude_code(local_app_data?)
        .into_iter()
        .find(|dir| exists_in(dir, binary))
}

#[cfg(test)]
mod tests {
    use super::*;

    fn scratch(name: &str) -> PathBuf {
        let dir = std::env::temp_dir().join(format!("spock-locate-{name}-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&dir);
        std::fs::create_dir_all(&dir).unwrap();
        dir
    }

    fn touch(path: &Path) {
        std::fs::create_dir_all(path.parent().unwrap()).unwrap();
        std::fs::write(path, b"").unwrap();
    }

    #[test]
    fn a_instalacao_da_pessoa_no_path_vence_e_nada_e_acrescentado() {
        let root = scratch("path");
        let bin = root.join("bin");
        touch(&bin.join(format!("claude{}", extensions()[0])));
        let path = std::env::join_paths([&bin]).unwrap();

        assert_eq!(missing_from_path("claude", &path, Some(&root)), None);
        let _ = std::fs::remove_dir_all(&root);
    }

    #[test]
    fn sem_o_binario_no_path_nem_em_outro_lugar_conhecido_nao_ha_o_que_acrescentar() {
        let root = scratch("vazio");
        let path = std::env::join_paths([root.join("nada")]).unwrap();

        assert_eq!(missing_from_path("codex", &path, Some(&root)), None);
        assert_eq!(missing_from_path("claude", &path, Some(&root)), None);
        let _ = std::fs::remove_dir_all(&root);
    }

    #[cfg(windows)]
    #[test]
    fn o_claude_code_do_app_do_claude_e_achado_na_versao_mais_nova() {
        let root = scratch("app");
        let code = root.join("Claude-Data").join("pacote").join("claude-code");
        touch(&code.join("2.1.9").join("aaa").join("claude.exe"));
        touch(&code.join("2.1.341").join("bbb").join("claude.exe"));
        let path = std::env::join_paths([root.join("nada")]).unwrap();

        let found = missing_from_path("claude", &path, Some(&root)).unwrap();

        assert_eq!(found, code.join("2.1.341").join("bbb"));
        let _ = std::fs::remove_dir_all(&root);
    }

    #[test]
    fn versoes_sao_comparadas_como_numeros_e_nao_como_texto() {
        assert!(version_key("2.1.341") > version_key("2.1.9"));
        assert!(version_key("10.0.0") > version_key("9.9.9"));
    }
}
