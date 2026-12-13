//! A credencial do canal da pessoa: 256 bits aleatórios por processo do motor, só na memória do host. Quem a apresenta no
//! `engine.hello` é tratado pelo motor como a pessoa; sem ela, como agente. Nunca vai a disco, a log, ao ambiente do motor
//! nem à UI, e o `Debug` não a mostra.

use std::fmt;

pub struct Credential(String);

impl Credential {
    /// Sem entropia do sistema não há credencial, e sem credencial o motor não sobe como canal da pessoa: falha, não cai
    /// em um valor previsível.
    pub fn generate() -> Result<Self, getrandom::Error> {
        let mut bytes = [0u8; 32];
        getrandom::fill(&mut bytes)?;
        Ok(Self::from_bytes(&bytes))
    }

    fn from_bytes(bytes: &[u8]) -> Self {
        Self(bytes.iter().map(|byte| format!("{byte:02x}")).collect())
    }

    pub fn reveal(&self) -> &str {
        &self.0
    }
}

impl fmt::Debug for Credential {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        formatter.write_str("Credential(<oculta>)")
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_credencial_tem_64_hex_e_cada_geracao_e_outra() {
        let first = Credential::generate().unwrap();
        let second = Credential::generate().unwrap();
        assert_eq!(first.reveal().len(), 64);
        assert!(first.reveal().chars().all(|c| c.is_ascii_hexdigit()));
        assert_ne!(first.reveal(), second.reveal());
    }

    #[test]
    fn o_debug_nao_mostra_o_valor() {
        let credential = Credential::from_bytes(&[0xab; 32]);
        assert_eq!(credential.reveal(), "ab".repeat(32));
        assert!(!format!("{credential:?}").contains("abab"));
    }
}
