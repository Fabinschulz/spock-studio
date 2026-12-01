import { app } from '@/shared/config/app';

import { createReporter } from '../domain/reporter';
import { readConsent } from './consent-store';
import { sendConsentToHost } from './host-consent';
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

/**
 * Na abertura: só liga quem ligou antes. O host recebe a mesma escolha, ligada ou não, para o envio dele e o do motor
 * seguirem a tela: sem destino neste build a tela diz que nada é enviado, e o host não envia por conta própria. Uma falha
 * ao iniciar o serviço nunca atrapalha o aplicativo.
 */
export function startErrorReporting(): void {
  const enabled = reporter.available && readConsent();
  void sendConsentToHost(enabled);
  if (enabled) void reporter.enable().catch(() => undefined);
}

/** Seguro de qualquer lugar: desligado, não faz nada. */
export function reportError(error: unknown): void {
  reporter.report(error);
}
