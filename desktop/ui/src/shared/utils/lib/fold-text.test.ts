import { describe, expect, it } from 'vitest';

import { foldText, matchesText } from './fold-text';

describe('foldText', () => {
  it('tira acento e caixa', () => {
    expect(foldText('Execução FALHOU')).toBe('execucao falhou');
  });
});

describe('matchesText', () => {
  it('exige todas as palavras, em qualquer ordem, ignorando acento e caixa', () => {
    expect(matchesText('Pedido de engenharia · Falhou', 'falhou pedido')).toBe(true);
    expect(matchesText('Pedido de engenharia · Falhou', 'ENGENHARIA')).toBe(true);
    expect(matchesText('Pedido de engenharia · Falhou', 'pedido concluido')).toBe(false);
  });

  it('busca vazia ou só com espaços combina com tudo', () => {
    expect(matchesText('qualquer coisa', '')).toBe(true);
    expect(matchesText('qualquer coisa', '   ')).toBe(true);
  });
});
