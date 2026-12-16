import { describe, expect, it } from 'vitest';

import { followCycle, showCycleOf } from './followed-cycle';

describe('followed-cycle', () => {
  it('abre a primeira tarefa do plano e não repete chave', () => {
    expect(followCycle(['A-1', 'A-2', 'A-1'])).toEqual({ keys: ['A-1', 'A-2'], active: 'A-1' });
  });

  it('sem tarefa, não há o que acompanhar', () => {
    expect(followCycle([])).toBeNull();
  });

  it('troca só para uma tarefa do mesmo plano', () => {
    const followed = followCycle(['A-1', 'A-2'])!;
    expect(showCycleOf(followed, 'A-2').active).toBe('A-2');
    expect(showCycleOf(followed, 'B-9')).toBe(followed);
  });
});
