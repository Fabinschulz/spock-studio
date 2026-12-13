import { describe, expect, it } from 'vitest';

import type { AssessmentExecution } from '@/shared/schema';

import { defaultStep, formatDuration, imageAtStep, screenshotsOf, stepLog } from './evidence';

type Scenario = AssessmentExecution['scenarios'][number];

const shot = (stepIndex: number) => ({
  id: `s-${stepIndex}`,
  kind: 'screenshot',
  file: `evidence/s/0${stepIndex + 1}-screenshot.png`,
  sha256: 'a'.repeat(64),
  bytes: 10,
  stepIndex,
  at: '2026-12-12T12:00:00Z'
});

const step = (index: number, state: string, detail: string | null = null) => ({
  index,
  kind: 'click',
  state,
  code: null,
  detail,
  durationMs: 1500
});

const scenario = (steps: Scenario['steps'], evidence: Scenario['evidence']): Scenario => ({
  scenarioId: 's',
  title: 'S',
  state: 'failed',
  code: null,
  reason: null,
  steps,
  evidence,
  notes: []
});

describe('evidências de tela', () => {
  it('só as imagens da tela entram, na ordem dos passos', () => {
    const text = { ...shot(1), kind: 'snapshot', file: 'evidence/s/02-snapshot.txt' };
    const result = scenario([step(0, 'done')], [shot(3), text, shot(0)]);

    expect(screenshotsOf(result).map((item) => item.stepIndex)).toEqual([0, 3]);
  });

  it('o passo sem imagem própria vê a mais recente antes dele, e o primeiro sem nenhuma anterior não vê nada', () => {
    const result = scenario([step(0, 'done'), step(1, 'done'), step(2, 'done'), step(3, 'done')], [shot(1), shot(3)]);

    expect(imageAtStep(result, 0)).toBeNull();
    expect(imageAtStep(result, 1)).toMatchObject({ own: true, evidence: { stepIndex: 1 } });
    expect(imageAtStep(result, 2)).toMatchObject({ own: false, evidence: { stepIndex: 1 } });
    expect(imageAtStep(result, 3)).toMatchObject({ own: true, evidence: { stepIndex: 3 } });
  });

  it('o registro diz o passo, o estado e o tempo, e o detalhe quando há', () => {
    const rows = stepLog(scenario([step(0, 'done'), step(1, 'unmet', 'LOCATOR_NOT_FOUND')], []));

    expect(rows.map((row) => [row.index, row.tone, row.detail])).toEqual([
      [0, 'success', null],
      [1, 'danger', 'LOCATOR_NOT_FOUND']
    ]);
  });

  it('abre no primeiro passo que não deu certo, ou no último quando tudo deu', () => {
    expect(defaultStep(scenario([step(0, 'done'), step(1, 'unmet'), step(2, 'skipped')], []))).toBe(1);
    expect(defaultStep(scenario([step(0, 'done'), step(1, 'done')], []))).toBe(1);
    expect(defaultStep(scenario([], []))).toBe(0);
  });

  it('formata o tempo em milissegundos ou segundos', () => {
    expect(formatDuration(420)).toBe('420 ms');
    expect(formatDuration(1500)).toBe('1,5 s');
  });
});
