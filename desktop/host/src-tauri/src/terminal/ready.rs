//! Digitar uma linha no shell só depois de ele terminar de se anunciar. No Windows, o ConPTY pergunta a posição do cursor
//! ao iniciar e espera a resposta da tela; texto que chega antes dela se mistura à pergunta. Esperar a saída do shell
//! ficar quieta por um instante leva a linha para depois do prompt, como se a pessoa a tivesse digitado.

use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant};

use super::{TerminalEvent, TerminalSink, Terminals};
use crate::lock;

const QUIET: Duration = Duration::from_millis(500);
const GIVE_UP: Duration = Duration::from_secs(8);
const POLL: Duration = Duration::from_millis(50);

/// Quando saiu a última saída do shell (`None` até a primeira).
#[derive(Clone, Default)]
pub struct Activity(Arc<Mutex<Option<Instant>>>);

impl Activity {
    fn touch(&self) {
        *lock(&self.0) = Some(Instant::now());
    }

    fn quiet_for(&self, span: Duration) -> bool {
        lock(&self.0).is_some_and(|last| last.elapsed() >= span)
    }
}

/// Repassa tudo ao destino de verdade e só anota quando a saída chegou.
pub struct ActivitySink {
    inner: Arc<dyn TerminalSink>,
    activity: Activity,
}

impl ActivitySink {
    pub fn wrap(inner: Arc<dyn TerminalSink>, activity: Activity) -> Arc<Self> {
        Arc::new(Self { inner, activity })
    }
}

impl TerminalSink for ActivitySink {
    fn event(&self, event: TerminalEvent) -> bool {
        if matches!(event, TerminalEvent::Output { .. }) {
            self.activity.touch();
        }
        self.inner.event(event)
    }

    fn note(&self, message: &str) {
        self.inner.note(message);
    }
}

impl Terminals {
    /// Escreve `line` quando o shell aquietou; se ele nunca falar, escreve ao fim do prazo, que é o que a pessoa faria.
    /// Sessão que acabou no meio do caminho desiste sem barulho: a tela já foi avisada do fim.
    pub fn type_when_quiet(&self, session_id: String, line: String, activity: Activity) {
        let terminals = self.clone();
        std::thread::spawn(move || {
            let start = Instant::now();
            while !activity.quiet_for(QUIET) && start.elapsed() < GIVE_UP {
                std::thread::sleep(POLL);
            }
            let _ = terminals.write(&session_id, &line);
        });
    }
}
