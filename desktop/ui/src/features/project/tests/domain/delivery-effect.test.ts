import { describe, expect, it } from 'vitest';

import type { ContextDeliveryEffect } from '@/shared/schema';

import { groupOutcome, readEffect, runStates } from '../../domain/delivery-effect';

const group = (completed: number, limited: number, failed: number, open = 0) => ({
  runs: completed + limited + failed + open,
  completed,
  completedWithLimitations: limited,
  failed,
  open
});

const effect = (
  withContext: ReturnType<typeof group>,
  withoutContext: ReturnType<typeof group>
): ContextDeliveryEffect => ({
  projectId: 'p-000000000001',
  since: '2026-12-01T00:00:00.000Z',
  minimumClosedRuns: 5,
  kinds: ['workflow'],
  withContext,
  withoutContext,
  runs: [{ runId: 'run-1', kind: 'workflow', state: 'failed' }]
});

describe('groupOutcome', () => {
  it('conta como terminadas só as que deram resultado e trata ressalva como sem falha', () => {
    expect(groupOutcome(group(2, 1, 1, 3))).toEqual({ closed: 4, withoutFailure: 3, rate: 0.75 });
  });

  it('sem execução terminada não há proporção', () => {
    expect(groupOutcome(group(0, 0, 0, 2))).toEqual({ closed: 0, withoutFailure: 0, rate: null });
  });
});

describe('readEffect', () => {
  it('sem execução com contexto não há o que comparar', () => {
    expect(readEffect(effect(group(0, 0, 0), group(3, 0, 0)))).toEqual({ kind: 'empty' });
  });

  it('abaixo do mínimo em qualquer dos grupos só mostra as contagens', () => {
    expect(readEffect(effect(group(5, 0, 0), group(2, 0, 1))).kind).toBe('few');
    expect(readEffect(effect(group(2, 0, 1), group(5, 0, 0))).kind).toBe('few');
  });

  it('com o mínimo nos dois grupos compara', () => {
    expect(readEffect(effect(group(4, 0, 1), group(3, 1, 1))).kind).toBe('comparable');
  });
});

describe('runStates', () => {
  it('indexa o estado pela execução e aceita não ter lido nada', () => {
    expect(runStates(effect(group(1, 0, 0), group(0, 0, 0))).get('run-1')).toBe('failed');
    expect(runStates(null).size).toBe(0);
  });
});
