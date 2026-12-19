import { describe, expect, it } from 'vitest';

import { deriveVerifications, type Evaluation } from '../../domain/verifications';

const judgment = {
  criteriaVersion: '1',
  scores: { plan_quality: 2, context_fit: 4, unknown_criterion: 5 },
  rationale: 'O plano é genérico demais.',
  evidence: [],
  model: 'gpt-4o-mini',
  modelVersion: 'gpt-4o-mini-2024-07-18'
};

const judged = (judge: 'passed' | 'failed'): Evaluation => ({ verdict: 'deterministic', judge, tokens: 120, judgment });

describe('deriveVerifications', () => {
  it('sem avaliação no resultado não há verificação nenhuma', () => {
    expect(deriveVerifications(undefined, [])).toEqual([]);
  });

  it('o juiz que passou traz as notas com rótulo em português e a marca do mínimo', () => {
    const [verification] = deriveVerifications(judged('passed'), []);

    expect(verification).toMatchObject({
      id: 'model-judge',
      label: 'Avaliação por modelo',
      status: 'passed',
      reason: null,
      tokens: 120,
      rationale: 'O plano é genérico demais.',
      model: 'gpt-4o-mini',
      modelVersion: 'gpt-4o-mini-2024-07-18',
      criteriaVersion: '1'
    });
    expect(verification!.scores).toEqual([
      { criterion: 'plan_quality', label: 'Qualidade do plano', score: 2, passing: false },
      { criterion: 'context_fit', label: 'Uso do conteúdo do projeto', score: 4, passing: true },
      { criterion: 'unknown_criterion', label: 'unknown_criterion', score: 5, passing: true }
    ]);
  });

  it('o juiz que reprovou fica "abaixo do mínimo", não "reprovado"', () => {
    expect(deriveVerifications(judged('failed'), [])[0]?.status).toBe('below-minimum');
  });

  it('sem rodar, o motivo é a mensagem do motor e não há notas', () => {
    const [verification] = deriveVerifications({ verdict: 'deterministic', judge: 'not_run', tokens: 0 }, [
      { code: 'TESTS_MISSING', message: 'sem teste' },
      { code: 'JUDGE_NOT_RUN', message: 'O juiz por modelo não é o veredito desta fase.' }
    ]);

    expect(verification).toMatchObject({
      status: 'not-run',
      reason: 'O juiz por modelo não é o veredito desta fase.',
      scores: [],
      rationale: ''
    });
  });

  it('sem a limitação do motor, ainda diz que não rodou', () => {
    const [verification] = deriveVerifications({ verdict: 'deterministic', judge: 'not_run', tokens: 0 }, []);

    expect(verification?.reason).toBe('Esta avaliação não foi executada.');
  });

  it('um juiz marcado como rodado, mas sem opinião registrada, conta como não executado', () => {
    const [verification] = deriveVerifications({ verdict: 'deterministic', judge: 'passed', tokens: 0 }, []);

    expect(verification?.status).toBe('not-run');
  });
});
