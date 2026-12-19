import { RUN_KINDS } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import { runEffect } from '../../domain/run-effect';
import { groupOfKind, kindOptions, kindsOfGroup } from '../../domain/run-kinds';

describe('grupos de tipo', () => {
  it('configurações são as três do projeto; o resto é pedido, e os dois grupos cobrem todos os tipos sem repetir', () => {
    expect(kindsOfGroup('settings')).toEqual(['apply', 'validate', 'revert']);
    const requests = kindsOfGroup('requests');
    expect([...requests, ...kindsOfGroup('settings')].sort()).toEqual([...RUN_KINDS].sort());
    expect(requests.every((kind) => groupOfKind(kind) === 'requests')).toBe(true);
  });

  it('um tipo novo do motor conta como pedido', () => {
    expect(groupOfKind('tipo-novo')).toBe('requests');
  });

  it('as opções do filtro seguem o grupo, com o nome que a pessoa lê', () => {
    expect(kindOptions(null)).toHaveLength(RUN_KINDS.length);
    expect(kindOptions('settings').map((option) => option.label)).toEqual([
      'Configuração aplicada',
      'Validação',
      'Reversão'
    ]);
  });
});

describe('efeito da execução', () => {
  const finished = { state: 'completed', changesApplied: false, reverted: false };

  it('revertida vence aplicada; sem alteração e terminada é "nada alterado"', () => {
    expect(runEffect({ ...finished, changesApplied: true, reverted: true })).toBe('reverted');
    expect(runEffect({ ...finished, changesApplied: true })).toBe('applied');
    expect(runEffect(finished)).toBe('none');
  });

  it('quem ainda não terminou, e não mexeu em nada, não afirma nada', () => {
    expect(runEffect({ ...finished, state: 'running' })).toBeNull();
    expect(runEffect({ ...finished, state: 'awaiting_approval' })).toBeNull();
    expect(runEffect({ state: 'running', changesApplied: true, reverted: false })).toBe('applied');
  });
});
