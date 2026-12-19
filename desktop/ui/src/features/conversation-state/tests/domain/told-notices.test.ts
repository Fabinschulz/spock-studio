import { describe, expect, it } from 'vitest';

import { createToldNotices, repeatedLines } from '../../domain/told-notices';

describe('ToldNotices', () => {
  it('uma linha dita por um pedido é repetição para o pedido seguinte, mas não para o próprio', () => {
    const told = createToldNotices();
    told.tell('s-1', ['Sem modelo.', 'Sem Harness.'], 'b-1');

    expect([...repeatedLines(told, 's-1', 'b-2', ['Sem modelo.', 'Outra coisa.'])]).toEqual(['Sem modelo.']);
    expect([...repeatedLines(told, 's-1', 'b-1', ['Sem modelo.', 'Sem Harness.'])]).toEqual([]);
  });

  it('quem disse primeiro continua sendo quem disse, mesmo que o aviso apareça de novo', () => {
    const told = createToldNotices();
    told.tell('s-1', ['Sem modelo.'], 'b-1');
    told.tell('s-1', ['Sem modelo.'], 'b-2');

    expect(told.toldBy('s-1', 'Sem modelo.')).toBe('b-1');
  });

  it('cada conversa tem a sua memória: uma conversa nova ouve o aviso de novo', () => {
    const told = createToldNotices();
    told.tell('s-1', ['Sem modelo.'], 'b-1');

    expect([...repeatedLines(told, 's-2', 'b-9', ['Sem modelo.'])]).toEqual([]);
  });

  it('quando o ambiente muda a conversa esquece o que disse', () => {
    const told = createToldNotices();
    told.tell('s-1', ['Sem modelo.'], 'b-1');

    told.forgetAll();

    expect([...repeatedLines(told, 's-1', 'b-2', ['Sem modelo.'])]).toEqual([]);
  });
});
