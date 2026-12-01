import { app } from '@/shared/config/app';

import { createReporter } from '../domain/reporter';
import { readConsent } from './consent-store';
import { sentryPort } from './sentry-port';

/**
 * O destino vem do build (`VITE_SENTRY_DSN`) e não do código: o repositório é público e não guarda o endereço. Sem ele,
 * esta versão não tem para onde enviar, e a tela diz isso.
 */
export const reporter = createReporter(sentryPort, {
  dsn: import.meta.env.VITE_SENTRY_DSN,
  release: app.version,
  environment: import.meta.env.MODE
});

/** Na abertura: só liga quem ligou antes. Uma falha ao iniciar o serviço nunca atrapalha o aplicativo. */
export function startErrorReporting(): void {
  if (readConsent()) void reporter.enable().catch(() => undefined);
}

/** Seguro de qualquer lugar: desligado, não faz nada. */
export function reportError(error: unknown): void {
  reporter.report(error);
}
