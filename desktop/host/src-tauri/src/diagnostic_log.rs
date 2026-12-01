//! As últimas linhas que o motor e o host escreveram, para a tela de Diagnóstico. Segredos e caminhos são redigidos
//! antes de guardar: a UI nunca recebe o caminho completo de um projeto, e uma linha de log não é exceção.

use std::collections::VecDeque;
use std::sync::{Arc, Mutex};
use std::time::{SystemTime, UNIX_EPOCH};

use serde::Serialize;

use crate::lock;
use crate::redaction::redact;

const CAPACITY: usize = 300;

#[derive(Debug, Clone, Copy, PartialEq, Serialize)]
#[serde(rename_all = "lowercase")]
pub enum Source {
    Motor,
    Host,
}

impl Source {
    fn label(self) -> &'static str {
        match self {
            Source::Motor => "motor",
            Source::Host => "host",
        }
    }
}

#[derive(Debug, Clone, PartialEq, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct LogEntry {
    pub at_ms: u64,
    pub source: Source,
    pub message: String,
}

#[derive(Default)]
struct DiagnosticLog {
    entries: Mutex<VecDeque<LogEntry>>,
}

impl DiagnosticLog {
    fn push(&self, source: Source, message: &str) {
        let mut entries = lock(&self.entries);
        if entries.len() == CAPACITY {
            entries.pop_front();
        }
        entries.push_back(LogEntry {
            at_ms: now_ms(),
            source,
            message: redact(message),
        });
    }

    fn snapshot(&self) -> Vec<LogEntry> {
        lock(&self.entries).iter().cloned().collect()
    }
}

/// O único canal de log do host: escreve no stderr e guarda a linha redigida para a tela. Quem registra recebe um clone
/// na criação, e o teste lê o que foi registrado sem subir o Tauri.
#[derive(Clone, Default)]
pub struct Diagnostics(Arc<DiagnosticLog>);

impl Diagnostics {
    pub fn host(&self, message: &str) {
        self.record(Source::Host, message);
    }

    pub fn motor(&self, message: &str) {
        self.record(Source::Motor, message);
    }

    fn record(&self, source: Source, message: &str) {
        eprintln!("[{}] {message}", source.label());
        self.0.push(source, message);
    }

    pub fn snapshot(&self) -> Vec<LogEntry> {
        self.0.snapshot()
    }
}

fn now_ms() -> u64 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map(|elapsed| elapsed.as_millis() as u64)
        .unwrap_or(0)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn os_clones_escrevem_no_mesmo_registro_e_a_linha_chega_redigida() {
        let diagnostics = Diagnostics::default();
        let engine = diagnostics.clone();

        engine.motor("subiu");
        diagnostics.host(r"falhou em C:\Users\ana\loja");

        let entries = diagnostics.snapshot();
        assert_eq!(
            entries
                .iter()
                .map(|entry| (entry.source, entry.message.as_str()))
                .collect::<Vec<_>>(),
            [
                (Source::Motor, "subiu"),
                (Source::Host, "falhou em [caminho]")
            ]
        );
    }

    #[test]
    fn guarda_so_as_ultimas_linhas() {
        let log = DiagnosticLog::default();
        for number in 0..(CAPACITY + 5) {
            log.push(Source::Motor, &format!("linha {number}"));
        }

        let entries = log.snapshot();
        assert_eq!(entries.len(), CAPACITY);
        assert_eq!(
            entries.first().map(|entry| entry.message.as_str()),
            Some("linha 5")
        );
        assert_eq!(
            entries.last().map(|entry| entry.message.as_str()),
            Some(format!("linha {}", CAPACITY + 4).as_str())
        );
    }
}
