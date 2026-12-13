import analyzeFixture from '@contracts/fixtures/golden/pipeline-decision-analyze.json';
import rejectFixture from '@contracts/fixtures/golden/pipeline-decision-reject.json';
import evaluateFixture from '@contracts/fixtures/golden/learning-lesson-evaluate.json';
import listFixture from '@contracts/fixtures/golden/learning-lesson-list.json';
import proposeFixture from '@contracts/fixtures/golden/learning-lesson-propose.json';
import { describe, expect, it } from 'vitest';
import {
  analysisResultSchema,
  decisionOutcomeSchema,
  lessonListResultSchema,
  lessonOutcomeSchema,
  lessonResultSchema
} from './delivery-decision';

// As fixtures são o que o motor respondeu de verdade (arquivos reais), geradas por IterationContractTests.
describe('contrato da decisão da entrega (fixtures do motor)', () => {
  it('a rejeição guarda a decisão, a análise, os artefatos preservados e só os passos reabertos', () => {
    const { decision, iterations, created } = decisionOutcomeSchema.parse(rejectFixture);

    expect(created).toBe(true);
    expect(decision.kind).toBe('reject');
    expect(decision.preserved.length).toBeGreaterThan(0);
    expect(decision.reopened.map((step) => step.stepId)).toEqual(decision.analysis?.startSteps);
    expect(iterations.decisions).toHaveLength(1);
    expect(iterations.outsideSpock.length).toBeGreaterThan(0);
  });

  it('a análise sem gravar nada traz a regra e a evidência de cada divergência', () => {
    const { analysis } = analysisResultSchema.parse(analyzeFixture);

    expect(analysis.method).toBeTruthy();
    for (const divergence of analysis.divergences) {
      expect(divergence.ruleId).toMatch(/^R-/);
      expect(divergence.evidence.length).toBeGreaterThan(0);
    }
    expect(analysis.limitations.length).toBeGreaterThan(0);
  });

  it('a lista de lições diz as seis camadas e a lição sem eval nunca é promovível', () => {
    const { lessons, layers } = lessonListResultSchema.parse(listFixture);

    expect(layers.map((layer) => layer.id).sort()).toEqual(
      [
        'agent_learning',
        'configuration_change',
        'engineering_lesson',
        'harness_policy',
        'project_memory',
        'task_memory'
      ].sort()
    );
    expect(lessons.length).toBeGreaterThan(0);

    const evaluated = lessonResultSchema.parse(evaluateFixture).lesson;
    expect(evaluated.verdict).toBe('no_eval_available');
    expect(evaluated.eligible).toBe(false);
    expect(evaluated.blocker).toBeTruthy();
    expect(evaluated.lesson.state).toBe('evaluated');
  });

  it('a lição proposta começa em "proposta" e é registrada como criada', () => {
    const { lesson, created } = lessonOutcomeSchema.parse(proposeFixture);

    expect(created).toBe(true);
    expect(lesson.lesson.state).toBe('proposed');
    expect(lesson.eligible).toBe(false);
  });
});
