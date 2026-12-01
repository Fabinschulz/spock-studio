//! Gravação de um arquivo pequeno de estado do aplicativo sem nunca deixá-lo pela metade.

use std::fs;
use std::io;
use std::path::Path;

/// Grava num arquivo temporário e renomeia por cima do destino. Cria a pasta se ela não existir.
pub fn write_atomic(file: &Path, bytes: &[u8]) -> io::Result<()> {
    if let Some(dir) = file.parent() {
        fs::create_dir_all(dir)?;
    }
    let mut tmp_name = file.as_os_str().to_owned();
    tmp_name.push(".tmp");
    let tmp = Path::new(&tmp_name);
    fs::write(tmp, bytes)?;
    fs::rename(tmp, file)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn grava_cria_a_pasta_e_substitui_o_conteudo_sem_deixar_temporario() {
        let dir = std::env::temp_dir().join(format!("spock-atomic-{}", std::process::id()));
        let file = dir.join("dentro").join("estado.json");

        write_atomic(&file, b"um").unwrap();
        write_atomic(&file, b"dois").unwrap();

        assert_eq!(fs::read_to_string(&file).unwrap(), "dois");
        assert!(!dir.join("dentro").join("estado.json.tmp").exists());
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn pasta_impossivel_de_criar_vira_erro() {
        let blocker =
            std::env::temp_dir().join(format!("spock-atomic-bloco-{}", std::process::id()));
        fs::write(&blocker, b"arquivo").unwrap();

        assert!(write_atomic(&blocker.join("estado.json"), b"x").is_err());
        let _ = fs::remove_file(&blocker);
    }
}
