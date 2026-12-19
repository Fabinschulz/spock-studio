import type { TaskPullRequest } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import { proofSealOf } from '../../domain/proof-seal';
import { pr } from '../support/run-guide-fixtures';

const HEAD = 'abc1234';

const review = (
  over: Partial<NonNullable<TaskPullRequest['review']>> = {}
): NonNullable<TaskPullRequest['review']> => ({
  reviewId: 'rev-00000000000a',
  verdict: 'approved',
  headCommit: `${HEAD}0123456789abcdef0123456789abcdef0`,
  createdAt: '2026-12-10T11:00:00+00:00',
  matchesHead: true,
  deliveryDecision: null,
  ...over
});

const checks = (
  over: Partial<NonNullable<TaskPullRequest['checks']>> = {}
): NonNullable<TaskPullRequest['checks']> => ({
  read: true,
  total: 3,
  passed: 3,
  failed: 0,
  running: 0,
  combinedStatus: null,
  ...over
});

const proven = (over: Partial<TaskPullRequest> = {}) =>
  pr({ headSha: HEAD, review: review(), checks: checks(), ...over });

describe('proofSealOf', () => {
  it('com a branch combinada, a revisão da ponta aprovada e todas as checagens passando, dá o selo com os números reais', () => {
    expect(proofSealOf(proven())).toEqual({
      label: 'Comprovado: 3 de 3 checagens',
      reviewLine: 'Revisão de código da ponta abc1234: aprovada.',
      asOf: '2026-12-10T12:00:00+00:00'
    });
  });

  it('aceita aprovada com ressalvas e diz isso', () => {
    const seal = proofSealOf(proven({ review: review({ verdict: 'approved_with_warnings' }) }));

    expect(seal?.reviewLine).toBe('Revisão de código da ponta abc1234: aprovada com ressalvas.');
  });

  it('uma checagem só fica no singular, e o status combinado success não atrapalha', () => {
    const seal = proofSealOf(proven({ checks: checks({ total: 1, passed: 1, combinedStatus: 'success' }) }));

    expect(seal?.label).toBe('Comprovado: 1 de 1 checagem');
  });

  it('sem a ponta curta, usa o começo do commit que a revisão leu', () => {
    expect(proofSealOf(proven({ headSha: null }))?.reviewLine).toContain('ponta abc1234:');
  });

  it('a decisão da pessoa de aprovar a entrega não muda nada; recusar tira o selo', () => {
    expect(proofSealOf(proven({ review: review({ deliveryDecision: 'approved' }) }))).not.toBeNull();
    expect(proofSealOf(proven({ review: review({ deliveryDecision: 'rejected' }) }))).toBeNull();
  });

  it.each<[string, TaskPullRequest | null]>([
    ['sem PR', null],
    ['PR achado só pela chave da tarefa', proven({ matchedBy: 'key' })],
    ['sem revisão da ponta', proven({ review: null })],
    ['motor antigo, sem o campo da revisão', proven({ review: undefined })],
    ['revisão que não casa com a ponta', proven({ review: review({ matchesHead: false }) })],
    ['veredito rejeitado', proven({ review: review({ verdict: 'rejected' }) })],
    ['veredito inconclusivo', proven({ review: review({ verdict: 'inconclusive' }) })],
    ['revisão que não rodou', proven({ review: review({ verdict: 'not_run' }) })],
    ['detalhe do PR não lido (sem checagens)', proven({ checks: null })],
    ['checagens que a credencial não alcança', proven({ checks: checks({ read: false, total: 0, passed: 0 }) })],
    ['nenhuma checagem existe', proven({ checks: checks({ total: 0, passed: 0 }) })],
    ['checagem ainda rodando', proven({ checks: checks({ passed: 2, running: 1 }) })],
    ['checagem que falhou', proven({ checks: checks({ passed: 2, failed: 1 }) })],
    ['checagens lidas pela metade', proven({ checks: checks({ total: 3, passed: 2 }) })],
    ['status combinado pendente', proven({ checks: checks({ combinedStatus: 'pending' }) })],
    ['status combinado com falha', proven({ checks: checks({ combinedStatus: 'failure' }) })]
  ])('não dá o selo: %s', (_name, pull) => {
    expect(proofSealOf(pull)).toBeNull();
  });
});
