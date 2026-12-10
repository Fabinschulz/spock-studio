import { describe, expect, it } from 'vitest';

import { readReturnTarget, returnDestination, returnState } from './return-target';

describe('origem da navegação', () => {
  it('o que uma tela entrega a outra volta inteiro', () => {
    const state = returnState({
      to: 'engineeringRequest',
      label: 'o pedido de engenharia',
      requestText: ' ajustar o frete '
    });

    expect(readReturnTarget(state)).toEqual({
      to: 'engineeringRequest',
      label: 'o pedido de engenharia',
      requestText: 'ajustar o frete'
    });
  });

  it('sem origem, com estado de outra forma ou com destino desconhecido não há atalho', () => {
    expect(readReturnTarget(null)).toBeNull();
    expect(readReturnTarget(undefined)).toBeNull();
    expect(readReturnTarget({ requestText: 'texto' })).toBeNull();
    expect(readReturnTarget({ returnTo: 'engineeringRequest' })).toBeNull();
    expect(readReturnTarget({ returnTo: { to: 'https://exemplo.com', label: 'fora' } })).toBeNull();
    expect(readReturnTarget({ returnTo: { to: 'toString', label: 'fora' } })).toBeNull();
    expect(readReturnTarget({ returnTo: { to: 'engineeringRequest', label: '  ' } })).toBeNull();
  });

  it('ignora um texto que não é texto ou está vazio', () => {
    expect(readReturnTarget({ returnTo: { to: 'home', label: 'o início', requestText: 3 } })).toEqual({
      to: 'home',
      label: 'o início'
    });
    expect(readReturnTarget({ returnTo: { to: 'home', label: 'o início', requestText: '  ' } })).toEqual({
      to: 'home',
      label: 'o início'
    });
  });

  it('volta para o endereço exato da origem, e só se ele for interno', () => {
    const target = { to: 'runs', label: 'a execução', path: '/execucao/run-1' } as const;
    expect(readReturnTarget(returnState(target))).toEqual(target);
    expect(returnDestination(target)).toEqual({ path: '/execucao/run-1' });

    for (const path of ['https://exemplo.com', '//exemplo.com', 'execucao/run-1', '/a b', '/a\\b', 3]) {
      expect(readReturnTarget({ returnTo: { ...target, path } })).toEqual({ to: 'runs', label: 'a execução' });
    }
  });

  it('volta para a rota com o texto no formato que a entrada de pedidos entrega', () => {
    expect(returnDestination({ to: 'engineeringRequest', label: 'o pedido', requestText: 'ajustar o frete' })).toEqual({
      path: '/pedido',
      state: { requestText: 'ajustar o frete' }
    });
    expect(returnDestination({ to: 'engineeringRequest', label: 'o pedido' })).toEqual({ path: '/pedido' });
  });
});
