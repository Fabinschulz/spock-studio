//! O envio de relatórios de erro do host (ADR-0012): captura os pânicos e as falhas inesperadas que o host registra, e
//! manda cada uma, depois de limpa (`event`), ao destino compilado no build. Ligado por padrão e desligável a qualquer
//! momento; a interface é a fonte da escolha, e `consent` a lembra entre uma abertura e outra. O motor recebe o mesmo
//! destino por variáveis de ambiente (`engine_environment`) e faz o envio dele.

mod consent;
mod event;

use std::panic::PanicHookInfo;
use std::path::PathBuf;
use std::sync::{Arc, Mutex, TryLockError};
use std::time::Duration;

use sentry::integrations::backtrace::ProcessStacktraceIntegration;
use sentry::integrations::contexts::ContextIntegration;
use sentry::integrations::panic::PanicIntegration;
use sentry::protocol::{Event, Level};
use sentry::transports::DefaultTransportFactory;
use sentry::types::Dsn;
use sentry::{Client, ClientOptions, TransportFactory};

use crate::diagnostic_log::Diagnostics;
use crate::lock;
use consent::Consent;
pub use consent::FILE_NAME;

// Um pânico não espera a rede por mais que isso: o processo está caindo.
const PANIC_FLUSH: Duration = Duration::from_secs(2);
const CLOSE_TIMEOUT: Duration = Duration::from_secs(2);

/// Para onde os relatórios vão. O texto original segue junto do endereço já interpretado porque é ele que o motor
/// recebe, do jeito que foi escrito no build.
#[derive(Clone)]
struct Destination {
    dsn: Dsn,
    text: String,
}

impl Destination {
    /// Vazio, ou que não seja um endereço válido, é sem destino.
    fn parse(raw: Option<&str>) -> Option<Self> {
        let text = raw.map(str::trim).filter(|text| !text.is_empty())?;
        Some(Self {
            dsn: text.parse().ok()?,
            text: text.to_string(),
        })
    }

    /// Lido na compilação e nunca guardado no repositório: o endereço entra pelo build de distribuição.
    fn compiled() -> Option<Self> {
        Self::parse(option_env!("SPOCK_SENTRY_DSN"))
    }
}

/// O que o host entrega ao motor para ele enviar os erros dele. Desligado, nada é definido.
fn engine_variables(
    destination: Option<&Destination>,
    release: &str,
) -> Vec<(&'static str, String)> {
    match destination {
        Some(destination) => vec![
            ("SPOCK_ERROR_REPORTING", "on".to_string()),
            ("SPOCK_SENTRY_DSN", destination.text.clone()),
            ("SPOCK_RELEASE", release.to_string()),
        ],
        None => Vec::new(),
    }
}

struct Inner {
    destination: Option<Destination>,
    release: &'static str,
    environment: &'static str,
    consent: Consent,
    /// O cliente do SDK; `None` com o envio desligado. Quem está em pânico só o lê com `try_lock`.
    client: Mutex<Option<Arc<Client>>>,
    /// Só os testes trocam o transporte; em produção é o do SDK.
    transport: Option<Arc<dyn TransportFactory>>,
    diagnostics: Diagnostics,
}

#[derive(Clone)]
pub struct ErrorReporting(Arc<Inner>);

impl ErrorReporting {
    pub fn load(file: PathBuf, diagnostics: Diagnostics) -> Self {
        Self::new(file, diagnostics, Destination::compiled(), None)
    }

    fn new(
        file: PathBuf,
        diagnostics: Diagnostics,
        destination: Option<Destination>,
        transport: Option<Arc<dyn TransportFactory>>,
    ) -> Self {
        let reporting = Self(Arc::new(Inner {
            destination,
            release: env!("CARGO_PKG_VERSION"),
            environment: if cfg!(debug_assertions) {
                "debug"
            } else {
                "release"
            },
            consent: Consent::new(file),
            client: Mutex::new(None),
            transport,
            diagnostics,
        }));
        // Sem destino não há o que ligar nem o que lembrar: o módulo não faz nada.
        if reporting.0.destination.is_some() {
            reporting.apply(reporting.0.consent.initial());
        }
        reporting
    }

    /// Chamado uma vez, na abertura. Os pânicos de qualquer thread passam por aqui; o aviso normal do Rust sai antes.
    pub fn install_panic_hook(&self) {
        let reporting = self.clone();
        let previous = std::panic::take_hook();
        std::panic::set_hook(Box::new(move |info| {
            previous(info);
            reporting.report_panic(info);
        }));
    }

    pub fn is_enabled(&self) -> bool {
        lock(&self.0.client).is_some()
    }

    /// A escolha da interface. Devolve se o envio ficou ligado: sem destino ou sem como guardar a escolha ele não liga,
    /// porque um "desligar" que não dura seria uma promessa falsa.
    pub fn set_enabled(&self, enabled: bool) -> bool {
        if self.0.destination.is_none() {
            return false;
        }
        let saved = self.0.consent.save(enabled);
        if let Err(error) = &saved {
            self.0.diagnostics.host(&format!(
                "não foi possível guardar a escolha do envio de erros; o envio fica desligado: {error}"
            ));
        }
        self.apply(enabled && saved.is_ok())
    }

    /// Uma falha inesperada que o host viu (o motor caiu, não subiu). A mensagem passa pela limpeza antes de sair.
    pub fn report_failure(&self, message: &str) {
        if let Some(client) = self.active_client() {
            client.capture_event(
                Event {
                    message: Some(message.to_string()),
                    level: Level::Error,
                    ..Default::default()
                },
                None,
            );
        }
    }

    /// As variáveis de ambiente do motor. Só valem para o processo que está subindo: a mudança de escolha chega ao
    /// motor na próxima abertura do aplicativo.
    pub fn engine_environment(&self) -> Vec<(&'static str, String)> {
        if self.is_enabled() {
            engine_variables(self.0.destination.as_ref(), self.0.release)
        } else {
            Vec::new()
        }
    }

    /// Na saída do aplicativo: o que está na fila ainda sai.
    pub fn shutdown(&self) {
        self.apply(false);
    }

    fn apply(&self, on: bool) -> bool {
        let on = on && self.0.destination.is_some();
        let closing = {
            let mut client = lock(&self.0.client);
            if on {
                client.get_or_insert_with(|| self.start_client());
                None
            } else {
                client.take()
            }
        };
        // Fora do lock: fechar espera a fila esvaziar, e o envio já está desligado para quem captura.
        if let Some(client) = closing {
            client.close(Some(CLOSE_TIMEOUT));
        }
        on
    }

    /// Só erros: sem desempenho, sem sessões, sem migalhas de pão e sem dado de pessoa. O SDK é montado sem as
    /// integrações padrão (e sem ler as variáveis `SENTRY_*` do ambiente da pessoa): entram só o sistema operacional e
    /// o runtime, e o tratamento da pilha. O pânico é capturado por `install_panic_hook`, que não depende dos hubs do
    /// SDK por thread.
    fn start_client(&self) -> Arc<Client> {
        let transport = self
            .0
            .transport
            .clone()
            .unwrap_or_else(|| Arc::new(DefaultTransportFactory));
        let mut options = ClientOptions::new()
            .release(self.0.release)
            .environment(self.0.environment)
            .send_default_pii(false)
            .max_breadcrumbs(0)
            .default_integrations(false)
            .add_integration(ContextIntegration::new().add_device(false))
            .add_integration(ProcessStacktraceIntegration)
            .before_send(event::before_send);
        options.dsn = self
            .0
            .destination
            .as_ref()
            .map(|destination| destination.dsn.clone());
        options.transport = Some(transport);
        Arc::new(Client::with_options(options))
    }

    fn active_client(&self) -> Option<Arc<Client>> {
        lock(&self.0.client).clone()
    }

    fn report_panic(&self, info: &PanicHookInfo<'_>) {
        // `try_lock`: a thread em pânico pode estar com o lock na mão, e esperar por ele a travaria de vez.
        let client = match self.0.client.try_lock() {
            Ok(client) => client.clone(),
            Err(TryLockError::Poisoned(poisoned)) => poisoned.into_inner().clone(),
            Err(TryLockError::WouldBlock) => None,
        };
        let Some(client) = client else { return };
        client.capture_event(PanicIntegration::new().event_from_panic_info(info), None);
        client.flush(Some(PANIC_FLUSH));
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use sentry::test::TestTransport;

    const DESTINATION: &str = "https://chave@o1.ingest.example/2";

    struct Fixture {
        reporting: ErrorReporting,
        transport: Arc<TestTransport>,
        file: PathBuf,
    }

    fn fixture(name: &str, destination: Option<&str>) -> Fixture {
        let dir =
            std::env::temp_dir().join(format!("spock-reporting-{}-{name}", std::process::id()));
        let _ = std::fs::remove_dir_all(&dir);
        let file = dir.join(FILE_NAME);
        let transport = TestTransport::new();
        let reporting = ErrorReporting::new(
            file.clone(),
            Diagnostics::default(),
            Destination::parse(destination),
            Some(Arc::new(transport.clone())),
        );
        Fixture {
            reporting,
            transport,
            file,
        }
    }

    #[test]
    fn o_destino_vem_de_texto_e_o_que_nao_e_endereco_e_sem_destino() {
        assert!(Destination::parse(Some(DESTINATION)).is_some());
        assert!(Destination::parse(Some("  ")).is_none());
        assert!(Destination::parse(Some("isto nao e um endereco")).is_none());
        assert!(Destination::parse(None).is_none());
    }

    #[test]
    fn as_variaveis_do_motor_levam_destino_e_versao_so_quando_ha_destino() {
        let dsn = Destination::parse(Some(DESTINATION));

        assert_eq!(
            engine_variables(dsn.as_ref(), "1.2.3"),
            [
                ("SPOCK_ERROR_REPORTING", "on".to_string()),
                ("SPOCK_SENTRY_DSN", DESTINATION.to_string()),
                ("SPOCK_RELEASE", "1.2.3".to_string()),
            ]
        );
        assert!(engine_variables(None, "1.2.3").is_empty());
    }

    #[test]
    fn sem_destino_o_modulo_nao_faz_nada() {
        let fixture = fixture("sem-destino", None);

        assert!(!fixture.reporting.set_enabled(true));
        fixture.reporting.report_failure("falhou");

        assert!(!fixture.reporting.is_enabled());
        assert!(fixture.reporting.engine_environment().is_empty());
        assert!(fixture.transport.fetch_and_clear_events().is_empty());
        assert!(!fixture.file.exists());
    }

    #[test]
    fn abre_ligado_por_padrao_e_o_motor_recebe_o_destino() {
        let fixture = fixture("padrao", Some(DESTINATION));

        assert!(fixture.reporting.is_enabled());
        let variables = fixture.reporting.engine_environment();
        assert!(variables.contains(&("SPOCK_ERROR_REPORTING", "on".to_string())));
        assert!(variables.contains(&("SPOCK_SENTRY_DSN", DESTINATION.to_string())));
        assert!(variables.contains(&("SPOCK_RELEASE", env!("CARGO_PKG_VERSION").to_string())));
    }

    #[test]
    fn a_falha_vai_limpa_e_com_componente_versao_e_ambiente() {
        let fixture = fixture("falha", Some(DESTINATION));

        fixture
            .reporting
            .report_failure(r"motor indisponível em C:\Users\ana\loja com sk-abc123def456ghi789");
        let mut events = fixture.transport.fetch_and_clear_events();

        assert_eq!(events.len(), 1);
        let event = events.remove(0);
        assert_eq!(
            event.message.as_deref(),
            Some("motor indisponível em [caminho] com [segredo]")
        );
        assert_eq!(
            event.tags.get("component").map(String::as_str),
            Some("host")
        );
        assert_eq!(event.release.as_deref(), Some(env!("CARGO_PKG_VERSION")));
        assert!(matches!(
            event.environment.as_deref(),
            Some("debug" | "release")
        ));
        assert!(event.server_name.is_none());
        assert!(event.user.is_none());
    }

    #[test]
    fn desligar_fecha_o_cliente_na_hora_e_o_motor_deixa_de_receber_o_destino() {
        let fixture = fixture("desligar", Some(DESTINATION));

        assert!(!fixture.reporting.set_enabled(false));
        fixture
            .reporting
            .report_failure("falhou depois de desligar");

        assert!(!fixture.reporting.is_enabled());
        assert!(fixture.reporting.engine_environment().is_empty());
        assert!(fixture.transport.fetch_and_clear_events().is_empty());
    }

    #[test]
    fn a_escolha_dura_para_a_abertura_seguinte() {
        let fixture = fixture("dura", Some(DESTINATION));
        fixture.reporting.set_enabled(false);

        let reopened = ErrorReporting::new(
            fixture.file.clone(),
            Diagnostics::default(),
            Destination::parse(Some(DESTINATION)),
            None,
        );

        assert!(!reopened.is_enabled());
        assert!(reopened.set_enabled(true));
        assert!(reopened.is_enabled());
    }

    #[test]
    fn se_nao_da_para_guardar_a_escolha_o_envio_fica_desligado() {
        let blocker =
            std::env::temp_dir().join(format!("spock-reporting-bloqueio-{}", std::process::id()));
        std::fs::write(&blocker, "arquivo no lugar da pasta").unwrap();
        let diagnostics = Diagnostics::default();
        let reporting = ErrorReporting::new(
            blocker.join(FILE_NAME),
            diagnostics.clone(),
            Destination::parse(Some(DESTINATION)),
            Some(Arc::new(TestTransport::new())),
        );

        assert!(!reporting.is_enabled());
        assert!(!reporting.set_enabled(true));
        assert!(!reporting.is_enabled());
        assert!(diagnostics
            .snapshot()
            .iter()
            .any(|entry| entry.message.contains("o envio fica desligado")));
        let _ = std::fs::remove_file(&blocker);
    }

    #[test]
    fn o_panico_de_qualquer_thread_vai_limpo() {
        let fixture = fixture("panico", Some(DESTINATION));
        fixture.reporting.install_panic_hook();

        let failed = std::thread::spawn(|| {
            panic!(r"quebrou ao abrir C:\Users\ana\loja");
        })
        .join();
        let events = fixture.transport.fetch_and_clear_events();

        assert!(failed.is_err());
        let event = events
            .iter()
            .find(|event| {
                event.exception.values.iter().any(|exception| {
                    exception.value.as_deref() == Some("quebrou ao abrir [caminho]")
                })
            })
            .expect("o pânico não foi capturado");
        assert_eq!(event.level, Level::Fatal);
        assert_eq!(
            event.tags.get("component").map(String::as_str),
            Some("host")
        );
    }
}
