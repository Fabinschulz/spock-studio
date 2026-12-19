import { beforeEach, describe, expect, it, vi } from 'vitest';

import { canRememberChoice, markNoticeSeen, noticeSeen, readConsent, writeConsent } from '../../service/consent-store';

beforeEach(() => {
  window.localStorage.clear();
  vi.restoreAllMocks();
});

describe('consentimento do envio de erros', () => {
  it('sem escolha guardada, está ligado: é o padrão', () => {
    expect(readConsent()).toBe(true);
  });

  it('só "desligado" desliga: a escolha da pessoa vence o padrão, e um valor desconhecido não desliga nada', () => {
    writeConsent(false);
    expect(readConsent()).toBe(false);

    writeConsent(true);
    expect(readConsent()).toBe(true);

    window.localStorage.setItem('spock.errorReporting', 'talvez');
    expect(readConsent()).toBe(true);
  });

  it('se o armazenamento não consegue guardar a escolha, o envio não liga: um "desligar" que não dura seria falso', () => {
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('cheio');
    });

    expect(canRememberChoice()).toBe(false);
    expect(readConsent()).toBe(false);
  });

  it('se o armazenamento recusa até a leitura, também fica desligado', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('bloqueado');
    });

    expect(readConsent()).toBe(false);
  });

  it('a verificação de armazenamento não deixa rastro nas preferências', () => {
    canRememberChoice();

    expect(window.localStorage.length).toBe(0);
  });
});

describe('aviso da primeira abertura', () => {
  it('começa por dar, e depois de dispensado não volta', () => {
    expect(noticeSeen()).toBe(false);

    markNoticeSeen();

    expect(noticeSeen()).toBe(true);
  });
});
