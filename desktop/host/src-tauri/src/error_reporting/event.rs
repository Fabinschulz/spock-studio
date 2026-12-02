//! O que sai do computador num relatório de erro passa por aqui, no `before_send` do SDK. A regra de segredos e caminhos
//! é a do registro do diagnóstico (`redaction`), e o que não é indispensável para corrigir o erro é removido, inclusive o
//! que o SDK acrescenta por conta própria. Nome de projeto, texto de pedido e conteúdo de arquivo nunca chegam aqui.

use sentry::protocol::{Event, Frame, Stacktrace, Values};

use crate::redaction::redact;

// Sistema operacional e runtime ajudam a reproduzir; o resto dos contextos (dispositivo, memória, cultura) não.
const KEPT_CONTEXTS: [&str; 3] = ["os", "rust", "runtime"];

pub fn before_send(event: Event<'static>) -> Option<Event<'static>> {
    let mut event = clean(event);
    event
        .tags
        .insert("component".to_string(), "host".to_string());
    Some(event)
}

fn clean(mut event: Event<'static>) -> Event<'static> {
    event.user = None;
    event.server_name = None;
    event.request = None;
    event.breadcrumbs = Values::new();
    event.extra.clear();
    event.modules.clear();
    event.logentry = None;
    event.culprit = None;
    event.transaction = None;
    event.template = None;
    event.threads = Values::new();
    event.debug_meta = Default::default();

    event.message = event.message.map(|message| redact(&message));
    for exception in event.exception.values.iter_mut() {
        exception.value = exception.value.take().map(|value| redact(&value));
        exception.raw_stacktrace = None;
        if let Some(mechanism) = exception.mechanism.as_mut() {
            mechanism.description = None;
            mechanism.data.clear();
        }
        clean_stacktrace(exception.stacktrace.as_mut());
    }
    clean_stacktrace(event.stacktrace.as_mut());

    event
        .contexts
        .retain(|name, _| KEPT_CONTEXTS.contains(&name.as_str()));
    for value in event.tags.values_mut() {
        *value = redact(value);
    }
    event
}

fn clean_stacktrace(stacktrace: Option<&mut Stacktrace>) {
    if let Some(stacktrace) = stacktrace {
        stacktrace.registers.clear();
        stacktrace.frames.iter_mut().for_each(clean_frame);
    }
}

/// Funções e módulos ficam: é por eles que o erro se agrupa. Caminhos de arquivo, valores de variáveis e trechos de
/// código não saem.
fn clean_frame(frame: &mut Frame) {
    frame.vars.clear();
    frame.pre_context.clear();
    frame.post_context.clear();
    frame.context_line = None;
    frame.abs_path = None;
    frame.filename = frame.filename.take().map(|name| redact(&name));
    frame.package = frame.package.take().map(|package| redact(&package));
}

#[cfg(test)]
mod tests {
    use super::*;
    use sentry::protocol::{Breadcrumb, Context, Exception, Mechanism, Request, User};

    fn frame(function: &str, filename: &str) -> Frame {
        Frame {
            function: Some(function.to_string()),
            filename: Some(filename.to_string()),
            abs_path: Some(filename.to_string()),
            lineno: Some(10),
            ..Default::default()
        }
    }

    fn event_with_everything() -> Event<'static> {
        let mut event = Event {
            message: Some("falhou ao abrir sk-abc123def456ghi789 em C:\\Users\\ana\\loja".into()),
            server_name: Some("maquina-da-ana".into()),
            user: Some(User {
                email: Some("ana@example.com".into()),
                ..Default::default()
            }),
            request: Some(Request {
                url: Some("http://localhost/projeto".parse().unwrap()),
                ..Default::default()
            }),
            culprit: Some("pedido do projeto loja".into()),
            transaction: Some("abrir projeto".into()),
            exception: vec![Exception {
                ty: "panic".into(),
                value: Some("senha=abc em /home/ana/loja/pedido.txt".into()),
                mechanism: Some(Mechanism {
                    ty: "panic".into(),
                    description: Some("conteudo".into()),
                    ..Default::default()
                }),
                stacktrace: Some(Stacktrace {
                    frames: vec![
                        frame("engine::boot", "C:\\Users\\ana\\spock\\src\\engine\\mod.rs"),
                        frame("recents::load", "src/recents.rs"),
                    ],
                    ..Default::default()
                }),
                ..Default::default()
            }]
            .into(),
            ..Default::default()
        };
        event.breadcrumbs.values.push(Breadcrumb::default());
        event
            .extra
            .insert("pedido".into(), "texto do pedido".into());
        event.modules.insert("crate".into(), "1.0".into());
        event.tags.insert("pasta".into(), "/home/ana/loja".into());
        event
            .contexts
            .insert("os".into(), Context::Os(Box::default()));
        event
            .contexts
            .insert("rust".into(), Context::Runtime(Box::default()));
        event
            .contexts
            .insert("device".into(), Context::Device(Box::default()));
        event
    }

    #[test]
    fn remove_o_que_identifica_a_pessoa_a_maquina_ou_o_conteudo() {
        let event = before_send(event_with_everything()).unwrap();

        assert!(event.user.is_none());
        assert!(event.server_name.is_none());
        assert!(event.request.is_none());
        assert!(event.breadcrumbs.values.is_empty());
        assert!(event.extra.is_empty());
        assert!(event.modules.is_empty());
        assert!(event.culprit.is_none());
        assert!(event.transaction.is_none());
        assert!(event.threads.values.is_empty());
    }

    #[test]
    fn segredos_e_caminhos_viram_marcadores_na_mensagem_na_excecao_e_nas_etiquetas() {
        let event = before_send(event_with_everything()).unwrap();

        assert_eq!(
            event.message.as_deref(),
            Some("falhou ao abrir [segredo] em [caminho]")
        );
        let exception = &event.exception.values[0];
        assert_eq!(
            exception.value.as_deref(),
            Some("senha=[segredo] em [caminho]")
        );
        assert!(exception.mechanism.as_ref().unwrap().description.is_none());
        assert_eq!(
            event.tags.get("pasta").map(String::as_str),
            Some("[caminho]")
        );
    }

    #[test]
    fn a_pilha_guarda_funcao_e_linha_mas_nao_o_caminho_da_maquina() {
        let event = before_send(event_with_everything()).unwrap();

        let frames = &event.exception.values[0]
            .stacktrace
            .as_ref()
            .unwrap()
            .frames;
        assert_eq!(frames[0].function.as_deref(), Some("engine::boot"));
        assert_eq!(frames[0].lineno, Some(10));
        assert_eq!(frames[0].filename.as_deref(), Some("[caminho]"));
        assert!(frames.iter().all(|frame| frame.abs_path.is_none()));
        assert_eq!(frames[1].filename.as_deref(), Some("src/recents.rs"));
    }

    #[test]
    fn so_o_sistema_e_o_runtime_ficam_nos_contextos() {
        let event = before_send(event_with_everything()).unwrap();

        let names: Vec<_> = event.contexts.keys().map(String::as_str).collect();
        assert_eq!(names, ["os", "rust"]);
    }

    #[test]
    fn todo_evento_leva_a_etiqueta_do_componente() {
        let event = before_send(Event::default()).unwrap();

        assert_eq!(
            event.tags.get("component").map(String::as_str),
            Some("host")
        );
    }
}
