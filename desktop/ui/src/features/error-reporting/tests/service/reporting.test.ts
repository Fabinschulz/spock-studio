import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const sendConsentToHost = vi.fn().mockResolvedValue(undefined);
const start = vi.fn().mockResolvedValue(undefined);

vi.mock('../../service/host-consent', () => ({ sendConsentToHost: (enabled: boolean) => sendConsentToHost(enabled) }));
vi.mock('../../service/sentry-port', () => ({
  sentryPort: { start: (config: unknown) => start(config), stop: vi.fn(), capture: vi.fn() }
}));

// O destino é lido quando o módulo carrega, então cada teste carrega o módulo de novo com o ambiente que quer.
async function openApp(dsn: string | undefined) {
  vi.stubEnv('VITE_SENTRY_DSN', dsn ?? '');
  vi.resetModules();
  const { startErrorReporting } = await import('../../service/reporting');
  startErrorReporting();
}

beforeEach(() => {
  window.localStorage.clear();
  sendConsentToHost.mockClear();
  start.mockClear();
});
afterEach(() => vi.unstubAllEnvs());

describe('abertura do envio de erros', () => {
  it('com destino e sem escolha guardada, liga o envio e conta ao host que está ligado', async () => {
    await openApp('https://chave@o1.ingest.example/2');

    expect(sendConsentToHost).toHaveBeenCalledExactlyOnceWith(true);
    await vi.waitFor(() => expect(start).toHaveBeenCalledTimes(1));
  });

  it('quem desligou continua desligado e o host também fica sabendo', async () => {
    window.localStorage.setItem('spock.errorReporting', 'off');

    await openApp('https://chave@o1.ingest.example/2');

    expect(sendConsentToHost).toHaveBeenCalledExactlyOnceWith(false);
    expect(start).not.toHaveBeenCalled();
  });

  it('sem destino na interface a tela diz que nada é enviado, então o host recebe desligado', async () => {
    await openApp(undefined);

    expect(sendConsentToHost).toHaveBeenCalledExactlyOnceWith(false);
    expect(start).not.toHaveBeenCalled();
  });
});
