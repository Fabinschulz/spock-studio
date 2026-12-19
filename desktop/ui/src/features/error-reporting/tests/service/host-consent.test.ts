import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { sendConsentToHost } from '../../service/host-consent';

const invoke = vi.fn();
vi.mock('@tauri-apps/api/core', () => ({ invoke: (...args: unknown[]) => invoke(...args) }));

const window_ = window as unknown as Record<string, unknown>;

beforeEach(() => {
  invoke.mockReset();
});
afterEach(() => {
  delete window_.__TAURI_INTERNALS__;
});

describe('escolha do envio de erros no host', () => {
  it('dentro do aplicativo, entrega a escolha ao host', async () => {
    window_.__TAURI_INTERNALS__ = {};
    invoke.mockResolvedValue(true);

    await sendConsentToHost(false);
    await sendConsentToHost(true);

    expect(invoke).toHaveBeenNthCalledWith(1, 'set_error_reporting', { enabled: false });
    expect(invoke).toHaveBeenNthCalledWith(2, 'set_error_reporting', { enabled: true });
  });

  it('no navegador, sem host, não chama nada', async () => {
    await sendConsentToHost(true);

    expect(invoke).not.toHaveBeenCalled();
  });

  it('se o host falha, a tela não quebra', async () => {
    window_.__TAURI_INTERNALS__ = {};
    invoke.mockImplementation(() => Promise.reject(new Error('sem host')));

    await expect(sendConsentToHost(true)).resolves.toBeUndefined();
  });
});
