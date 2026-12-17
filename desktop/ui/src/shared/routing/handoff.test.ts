import { describe, expect, it } from 'vitest';

import { handoffState, readHandoff, readHandoffBootId, readHandoffTaskType } from './handoff';

describe('repasse do pedido entre telas', () => {
  it('o texto vai aparado e volta como foi escrito', () => {
    expect(readHandoff(handoffState('  trocar a autenticação  '))).toBe('trocar a autenticação');
  });

  it.each([null, undefined, 'texto solto', 42, {}, { requestText: 7 }, { requestText: '   ' }])(
    'um estado que não é um pedido (%j) é ignorado',
    (state) => {
      expect(readHandoff(state)).toBeNull();
    }
  );

  it('o tipo do item viaja com o pedido e some quando não veio de uma tarefa', () => {
    expect(readHandoffTaskType(handoffState('Atuar na tarefa APP-1: x', ' Bug '))).toBe('Bug');
    expect(readHandoffTaskType(handoffState('trocar a autenticação'))).toBeNull();
    expect(readHandoffTaskType(handoffState('x', '   '))).toBeNull();
    expect(readHandoffTaskType({ taskType: 7 })).toBeNull();
    expect(readHandoffTaskType(null)).toBeNull();
  });

  it('o Boot de origem viaja com o pedido e some quando não veio de um', () => {
    expect(readHandoffBootId(handoffState('configurar', undefined, ' boot-0123456789ab '))).toBe('boot-0123456789ab');
    expect(readHandoffBootId(handoffState('configurar'))).toBeNull();
    expect(readHandoffBootId(handoffState('configurar', undefined, '   '))).toBeNull();
    expect(readHandoffBootId({ bootId: 7 })).toBeNull();
    expect(readHandoffBootId(null)).toBeNull();
  });
});
