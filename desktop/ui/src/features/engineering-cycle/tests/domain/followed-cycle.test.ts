import { describe, expect, it } from 'vitest';

import { activeBlocker, followCycle, showCycleOf } from '../../domain/followed-cycle';

const free = (key: string) => ({ key, blockedBy: null });

describe('followed-cycle', () => {
  it('abre a primeira tarefa do plano e não repete chave', () => {
    expect(followCycle([free('A-1'), free('A-2'), free('A-1')])).toEqual({
      targets: [free('A-1'), free('A-2')],
      active: 'A-1'
    });
  });

  it('sem tarefa, não há o que acompanhar', () => {
    expect(followCycle([])).toBeNull();
  });

  it('troca só para uma tarefa do mesmo plano', () => {
    const followed = followCycle([free('A-1'), free('A-2')])!;
    expect(showCycleOf(followed, 'A-2').active).toBe('A-2');
    expect(showCycleOf(followed, 'B-9')).toBe(followed);
  });

  it('guarda a execução do pedido que abriu o ciclo', () => {
    expect(followCycle([free('A-1')], 'run-1')).toEqual({ targets: [free('A-1')], active: 'A-1', runId: 'run-1' });
    expect(followCycle([free('A-1')])).not.toHaveProperty('runId');
  });

  it('o bloqueio do plano acompanha a tarefa aberta', () => {
    const followed = followCycle([free('A-1'), { key: 'A-2', blockedBy: 'Sem critérios de aceite.' }])!;
    expect(activeBlocker(followed)).toBeNull();
    expect(activeBlocker(showCycleOf(followed, 'A-2'))).toBe('Sem critérios de aceite.');
  });
});
