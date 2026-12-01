import { describe, expect, it } from 'vitest';

import { ASK_KINDS, ASK_OPTIONS, suggestAskKind } from './intent';
import { ASK_STARTERS } from './starters';

describe('cartões de começo', () => {
  it('há um para cada caminho da entrada de pedidos, sem repetir nenhum', () => {
    expect(ASK_STARTERS.map((starter) => starter.kind).sort()).toEqual([...ASK_KINDS].sort());
  });

  it('o exemplo de cada um cai no caminho que o cartão diz, mesmo sem a pessoa marcar o tipo', () => {
    for (const starter of ASK_STARTERS)
      expect(suggestAskKind(starter.example), ASK_OPTIONS[starter.kind].label).toBe(starter.kind);
  });

  it('só a ideia termina em espaço, para a pessoa continuar a frase; os outros são pedidos completos', () => {
    for (const starter of ASK_STARTERS)
      expect(starter.example.endsWith(' '), starter.title).toBe(starter.kind === 'idea');
  });
});
