import executionFixture from '@contracts/fixtures/golden/quality-assessment-execution.json';
import { describe, expect, it } from 'vitest';

import { executionSchema } from '@/shared/schema';

import { executionGlanceSummary, failureClassHintLine, stepsReading } from '../../domain/assessment-execution-readings';

const execution = executionSchema.parse(executionFixture.execution);

describe('assessment-execution-readings', () => {
  it('resume totais e estado sem inventar saude', () => {
    const summary = executionGlanceSummary(execution);
    expect(summary).toMatch(/passaram/);
    expect(summary).not.toMatch(/saude|nota unica|score/i);
  });

  it('explica passos com tempos do motor', () => {
    expect(stepsReading(execution)).toMatch(/passo/);
  });

  it('sem classes de falha nao inventa linha', () => {
    expect(failureClassHintLine(execution)).toBeNull();
  });
});
