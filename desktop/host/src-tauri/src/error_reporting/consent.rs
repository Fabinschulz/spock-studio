//! A escolha de enviar ou não relatórios de erro, guardada num arquivo pequeno para valer já na abertura seguinte, antes
//! de a interface carregar. A interface é a fonte da escolha; este arquivo só a lembra entre uma abertura e outra.

use std::io;
use std::path::PathBuf;

use serde::{Deserialize, Serialize};

use crate::atomic_file::write_atomic;

pub const FILE_NAME: &str = "error-reporting.json";

#[derive(Serialize, Deserialize)]
struct Stored {
    enabled: bool,
}

pub struct Consent {
    file: PathBuf,
}

impl Consent {
    pub fn new(file: PathBuf) -> Self {
        Self { file }
    }

    /// O que vale ao abrir. Sem arquivo é o padrão da ADR-0012, ligado, mas só se der para guardar a escolha: um
    /// "desligar" que não dura seria uma promessa falsa. Arquivo ilegível fica desligado, porque não há como saber se
    /// a pessoa já tinha desligado.
    pub fn initial(&self) -> bool {
        match std::fs::read_to_string(&self.file) {
            Ok(text) => serde_json::from_str::<Stored>(&text)
                .map(|stored| stored.enabled)
                .unwrap_or(false),
            Err(error) if error.kind() == io::ErrorKind::NotFound => self.save(true).is_ok(),
            Err(_) => false,
        }
    }

    pub fn save(&self, enabled: bool) -> io::Result<()> {
        write_atomic(&self.file, &serde_json::to_vec(&Stored { enabled })?)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn consent(name: &str) -> Consent {
        let dir = std::env::temp_dir().join(format!("spock-consent-{}-{name}", std::process::id()));
        let _ = std::fs::remove_dir_all(&dir);
        Consent::new(dir.join(FILE_NAME))
    }

    #[test]
    fn sem_arquivo_o_padrao_e_ligado_e_a_escolha_ja_fica_guardada() {
        let consent = consent("ausente");

        assert!(consent.initial());
        assert!(consent.file.exists());
        assert!(consent.initial());
    }

    #[test]
    fn a_ultima_escolha_vale_na_abertura_seguinte() {
        let consent = consent("escolha");

        consent.save(false).unwrap();
        assert!(!consent.initial());

        consent.save(true).unwrap();
        assert!(consent.initial());
    }

    #[test]
    fn arquivo_corrompido_fica_desligado() {
        let consent = consent("corrompido");
        consent.save(true).unwrap();
        std::fs::write(&consent.file, "{ nao e json").unwrap();

        assert!(!consent.initial());
    }

    #[test]
    fn se_nao_da_para_guardar_a_escolha_nao_liga() {
        let blocker =
            std::env::temp_dir().join(format!("spock-consent-bloqueio-{}", std::process::id()));
        std::fs::write(&blocker, "arquivo no lugar da pasta").unwrap();
        let consent = Consent::new(blocker.join(FILE_NAME));

        assert!(!consent.initial());
        assert!(consent.save(true).is_err());
        let _ = std::fs::remove_file(&blocker);
    }
}
