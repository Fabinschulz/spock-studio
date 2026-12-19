import { describe, expect, it } from 'vitest';

import { countCycleStages } from '../../domain/cycle-glance';
import { emptyCycle, type CycleStage, type StageId, type StageState } from '../../domain/cycle-stages';

const stage = (state: StageState, id: StageId = 'demand'): CycleStage => ({
  id,
  title: id,
  state,
  headline: '',
  reason: null,
  gaps: [],
  steps: [],
  evidence: [],
  next: ''
});

describe('countCycleStages', () => {
  it('conta done, atencao, pendente e sem dado sem misturar', () => {
    const counts = countCycleStages([
      stage('done', 'demand'),
      stage('in_progress', 'planning'),
      stage('blocked', 'engineering'),
      stage('failed', 'quality'),
      stage('pending', 'pullRequest'),
      stage('no_data', 'qa'),
      stage('dismissed', 'delivery')
    ]);
    expect(counts).toEqual({ done: 1, attention: 3, pending: 1, noData: 2 });
  });

  it('ciclo vazio trata todas as etapas como sem dado', () => {
    const counts = countCycleStages(emptyCycle('ainda nao entrou'));
    expect(counts.noData).toBe(7);
    expect(counts.done).toBe(0);
    expect(counts.attention).toBe(0);
  });
});
