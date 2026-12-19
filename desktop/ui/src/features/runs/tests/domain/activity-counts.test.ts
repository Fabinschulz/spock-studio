import { describe, expect, it } from 'vitest';

import type { RunItem } from '@/shared/schema';

import { countOpenActivity } from '../../domain/activity-counts';

const run = (state: string) => ({ runId: state, state }) as RunItem;

describe('countOpenActivity', () => {
  it('separa o que espera a pessoa do que só está andando', () => {
    const counts = countOpenActivity([
      run('awaiting_approval'),
      run('requires_intervention'),
      run('running'),
      run('validating')
    ]);

    expect(counts).toEqual({ waiting: 2, running: 2 });
  });

  it('sem execuções abertas, ambos são zero', () => {
    expect(countOpenActivity([])).toEqual({ waiting: 0, running: 0 });
  });
});
