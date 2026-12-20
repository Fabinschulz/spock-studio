import notAssessedFixture from '@contracts/fixtures/golden/task-readiness-not-assessed.json';
import viewFixture from '@contracts/fixtures/golden/task-readiness-view.json';
import { describe, expect, it } from 'vitest';

import { taskReadinessViewSchema } from './task-readiness';

// As fixtures são o que o motor respondeu de verdade, geradas por TaskReadinessServiceTests.
describe('contrato da tarefa impedida (fixtures do motor)', () => {
  it('a tarefa impedida traz perguntas com o porquê, quem costuma responder, a evidência e as respostas registradas', () => {
    const view = taskReadinessViewSchema.parse(viewFixture);

    expect(view.state).toBe('blocked');
    expect(view.blockingOpen).toBeGreaterThan(0);
    const questions = view.round?.questions ?? [];
    expect(questions.length).toBeGreaterThan(1);
    for (const question of questions) {
      expect(question.why.length).toBeGreaterThan(0);
      expect(question.owners.length).toBeGreaterThan(0);
    }
    expect(questions.some((question) => question.answers.some((answer) => !answer.valid))).toBe(true);
    expect(questions.some((question) => question.status === 'answered')).toBe(true);
    expect(questions.some((question) => question.status === 'dismissed' && !question.blocking)).toBe(true);
    expect(questions.every((question) => question.status !== 'dismissed' || !question.blocking)).toBe(true);
    expect(questions.some((question) => question.parentId !== null)).toBe(true);
  });

  it('o histórico lista cada rodada, em ordem, com o que abriu e o que fechou', () => {
    const view = taskReadinessViewSchema.parse(viewFixture);

    expect(view.history.map((item) => item.round)).toEqual(view.history.map((_, index) => index + 1));
    expect(view.history[0]?.opened.length).toBeGreaterThan(0);
  });

  it('a tarefa nunca avaliada diz a razão e não inventa rodada nem estado liberado', () => {
    const view = taskReadinessViewSchema.parse(notAssessedFixture);

    expect(view.state).toBe('not_assessed');
    expect(view.round).toBeNull();
    expect(view.reason?.code.length).toBeGreaterThan(0);
  });
});
