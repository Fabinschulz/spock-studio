import executionFixture from '@contracts/fixtures/golden/quality-assessment-execution.json';
import { describe, expect, it } from 'vitest';

import type { AssessmentExecution } from '@/shared/schema';

import { executionMetrics, formatDuration } from '../../domain/metrics';

const step = (index: number, kind: string, state: string, durationMs: number) => ({
  index,
  kind,
  state,
  code: null,
  detail: null,
  durationMs
});

const execution = (): AssessmentExecution => ({
  ...(executionFixture.execution as AssessmentExecution),
  scenarios: [
    {
      scenarioId: 'a',
      title: 'Entrar',
      state: 'passed',
      code: null,
      reason: null,
      evidence: [],
      notes: [],
      steps: [step(0, 'open', 'done', 1200), step(1, 'click', 'done', 300)]
    },
    {
      scenarioId: 'b',
      title: 'Pedidos',
      state: 'failed',
      code: 'EXPECTATION_NOT_MET',
      reason: null,
      evidence: [],
      notes: [],
      steps: [step(0, 'open', 'done', 900), step(1, 'wait_text', 'unmet', 5000), step(2, 'click', 'skipped', 0)]
    }
  ]
});

describe('métricas da execução', () => {
  it('soma o tempo por cenário e acha o passo mais lento', () => {
    const metrics = executionMetrics(execution());

    expect(metrics.scenarios.map((scenario) => [scenario.id, scenario.durationMs])).toEqual([
      ['a', 1500],
      ['b', 5900]
    ]);
    expect(metrics.stepsMs).toBe(7400);
    expect(metrics.slowest).toEqual({ scenarioTitle: 'Pedidos', position: 2, kind: 'wait_text', durationMs: 5000 });
  });

  it('um passo pulado conta como problema mas não entra na média, que só olha o que rodou', () => {
    const metrics = executionMetrics(execution());

    expect(metrics.steps).toBe(5);
    expect(metrics.stepsWithProblem).toBe(2);
    expect(metrics.averageStepMs).toBe(Math.round(7400 / 4));
  });

  it('sem passos não há média nem passo mais lento', () => {
    const empty = executionMetrics({ ...execution(), scenarios: [] });

    expect(empty).toMatchObject({ steps: 0, stepsMs: 0, averageStepMs: 0, slowest: null });
  });

  it('mostra milissegundos até um segundo e segundos com vírgula depois', () => {
    expect(formatDuration(420)).toBe('420 ms');
    expect(formatDuration(1500)).toBe('1,5 s');
    expect(formatDuration(12000)).toBe('12,0 s');
  });
});
