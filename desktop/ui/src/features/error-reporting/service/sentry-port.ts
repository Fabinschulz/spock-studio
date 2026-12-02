import type { ReportingPort } from '../domain/reporter';
import { scrubEvent } from '../domain/scrub';

/**
 * A única peça que conhece o SDK. Ele é carregado só quando a pessoa liga o envio: desligado, nem entra na memória.
 * A configuração é a mínima de propósito: só erros, sem desempenho, sem gravação de sessão, sem migalhas de pão e sem dado
 * de pessoa. O que sobra ainda passa pela limpeza antes de sair do computador.
 */
export const sentryPort: ReportingPort = {
  async start({ dsn, release, environment }) {
    const Sentry = await import('@sentry/react');
    Sentry.init({
      dsn,
      release,
      environment,
      // Só o que captura erro: nenhuma integração de cliques, rede, console ou navegação, que viraria migalha de pão.
      defaultIntegrations: false,
      integrations: [
        Sentry.globalHandlersIntegration(),
        Sentry.linkedErrorsIntegration(),
        Sentry.dedupeIntegration(),
        // Traz o identificador do navegador; a limpeza descarta o resto da requisição e guarda só ele.
        Sentry.httpContextIntegration(),
        Sentry.inboundFiltersIntegration(),
        Sentry.functionToStringIntegration()
      ],
      tracesSampleRate: 0,
      sendDefaultPii: false,
      maxBreadcrumbs: 0,
      // Nem o aviso de eventos descartados sai sem a pessoa saber.
      sendClientReports: false,
      initialScope: { tags: { component: 'ui' } },
      beforeSend: (event) => scrubEvent(event)
    });
  },

  async stop() {
    const Sentry = await import('@sentry/react');
    await Sentry.close();
  },

  capture(error) {
    void import('@sentry/react').then((Sentry) => Sentry.captureException(error));
  }
};
