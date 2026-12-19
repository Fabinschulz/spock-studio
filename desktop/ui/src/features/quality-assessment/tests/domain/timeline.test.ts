import executionFixture from '@contracts/fixtures/golden/quality-assessment-execution.json';
import { describe, expect, it } from 'vitest';

import type { AssessmentExecution } from '@/shared/schema';

import { FAILURE_CLASS_ORDER } from '../../domain/labels';
import { failureCounts, timelineRows } from '../../domain/timeline';

const base = executionFixture.execution as AssessmentExecution;

const failedRun: AssessmentExecution = {
  ...base,
  scenarios: [
    {
      ...base.scenarios[0]!,
      scenarioId: 'a',
      title: 'Entrar',
      state: 'failed',
      code: 'EXPECTATION_NOT_MET',
      failureClass: 'functional'
    },
    {
      ...base.scenarios[0]!,
      scenarioId: 'b',
      title: 'Pagar',
      state: 'blocked',
      code: 'LOCATOR_AMBIGUOUS',
      failureClass: 'plan'
    },
    {
      ...base.scenarios[0]!,
      scenarioId: 'c',
      title: 'Sair',
      state: 'failed',
      code: 'EXPECTATION_NOT_MET',
      failureClass: 'functional'
    },
    { ...base.scenarios[0]!, scenarioId: 'd', title: 'Ver', state: 'passed' }
  ],
  timeline: [
    { at: '2026-11-10T12:00:00+00:00', kind: 'run_started' },
    { at: '2026-11-10T12:00:01+00:00', kind: 'scenario_started', scenarioId: 'a' },
    { at: '2026-11-10T12:00:02+00:00', kind: 'step_finished', scenarioId: 'a', stepIndex: 0, state: 'done' },
    { at: '2026-11-10T12:00:03+00:00', kind: 'paused' },
    { at: '2026-11-10T12:00:33+00:00', kind: 'resumed' },
    {
      at: '2026-11-10T12:00:34+00:00',
      kind: 'step_finished',
      scenarioId: 'a',
      stepIndex: 1,
      state: 'unmet',
      code: 'EXPECTATION_NOT_MET'
    },
    { at: '2026-11-10T12:00:35+00:00', kind: 'run_finished', state: 'cancelled', code: 'RUN_CANCELLED' }
  ]
};

describe('linha do tempo da execução', () => {
  it('deixa de fora o passo que deu certo e mantém a ordem do motor', () => {
    const rows = timelineRows(failedRun);

    expect(rows.map((row) => row.text)).toEqual([
      'A execução começou.',
      'O cenário "Entrar" começou.',
      'A pessoa pausou a execução.',
      'A pessoa retomou a execução.',
      'Passo 2 do cenário "Entrar": não se cumpriu (EXPECTATION_NOT_MET).',
      'A execução foi cancelada (RUN_CANCELLED).'
    ]);
  });

  it('a pausa, a retomada e a falha têm destaque; o resto não', () => {
    const tones = timelineRows(failedRun).map((row) => row.tone);

    expect(tones).toEqual(['neutral', 'neutral', 'warning', 'warning', 'danger', 'neutral']);
  });

  it('um resultado gravado antes da linha do tempo existir não tem linhas, e não quebra', () => {
    expect(timelineRows({ ...base, timeline: undefined })).toEqual([]);
    expect(timelineRows({ ...base, timeline: null })).toEqual([]);
  });

  it('o golden do motor, com um cenário que passou, só mostra o começo e o fim', () => {
    expect(timelineRows(base).map((row) => row.text)).toEqual([
      'A execução começou.',
      'O cenário "Abrir o painel" começou.',
      'O cenário "Abrir o painel" terminou: passou.',
      'A execução terminou.'
    ]);
  });
});

describe('falhas por tipo', () => {
  it('conta só os cenários com tipo, na ordem fixa, sem os tipos que não apareceram', () => {
    expect(failureCounts(failedRun, FAILURE_CLASS_ORDER)).toEqual([
      { failureClass: 'functional', count: 2 },
      { failureClass: 'plan', count: 1 }
    ]);
    expect(failureCounts(base, FAILURE_CLASS_ORDER)).toEqual([]);
  });
});
