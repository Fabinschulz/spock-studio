import { beforeEach, describe, expect, it, vi } from 'vitest';

import { readConsent, writeConsent } from './consent-store';

beforeEach(() => {
  window.localStorage.clear();
  vi.restoreAllMocks();
});

describe('consentimento do envio de erros', () => {
  it('sem escolha guardada, está desligado', () => {
    expect(readConsent()).toBe(false);
  });

  it('só "ligado" liga: qualquer outro valor guardado conta como desligado', () => {
    writeConsent(true);
    expect(readConsent()).toBe(true);

    writeConsent(false);
    expect(readConsent()).toBe(false);

    window.localStorage.setItem('spock.errorReporting', 'talvez');
    expect(readConsent()).toBe(false);
  });

  it('se o armazenamento recusa a leitura, fica desligado em vez de adivinhar', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('bloqueado');
    });

    expect(readConsent()).toBe(false);
  });
});
