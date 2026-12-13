import confirmComment from '@contracts/fixtures/golden/pr-ops-confirm-comment.json';
import confirmCreate from '@contracts/fixtures/golden/pr-ops-confirm-create.json';
import prepareComment from '@contracts/fixtures/golden/pr-ops-prepare-comment.json';
import prepareMerge from '@contracts/fixtures/golden/pr-ops-prepare-merge.json';
import { describe, expect, it } from 'vitest';

import { prConfirmResultSchema, prPrepareResultSchema } from './pull-request-actions';

// As fixtures são o que o motor respondeu de verdade a um provedor FALSO (PullRequestOpsContractTests): nada aqui foi provado contra o GitHub real.
describe('contrato das operações de pull request (fixtures do motor)', () => {
  it('o comentário vem com o texto exato, a confirmação e o que a ação não faz', () => {
    const { proposal } = prPrepareResultSchema.parse(prepareComment);

    expect(proposal.action).toBe('comment');
    expect(proposal.level).toBe('always');
    expect(proposal.content.text).toBe('Conferi o cálculo do frete.');
    expect(proposal.canConfirm).toBe(true);
    expect(proposal.confirmationId).toMatch(/^prc-/);
    expect(proposal.distinction).toMatch(/Não aprova nada e não mescla/);
    expect(proposal.mergeSummary).toBeNull();
  });

  it('o merge traz o resumo do que será mesclado e diz que não é aprovar o PR nem a avaliação do Spock', () => {
    const { proposal } = prPrepareResultSchema.parse(prepareMerge);

    expect(proposal.mergeSummary?.method).toBe('squash');
    expect(proposal.mergeSummary?.allowedMethods).toContain('squash');
    expect(proposal.mergeSummary?.checks.failed).toBe(0);
    expect(proposal.distinction).toMatch(/diferente de aprovar o pull request e de aprovar a avaliação do Spock/);
    expect(proposal.preconditions.every((item) => item.status === 'ok')).toBe(true);
  });

  it('o resultado de criar diz se o passo do ciclo andou', () => {
    const { result } = prConfirmResultSchema.parse(confirmCreate);

    expect(result.action).toBe('create');
    expect(result.cycle).toMatchObject({ registered: true, stepAdvanced: true });
  });

  it('o resultado de comentar não mexe no ciclo', () => {
    const { result } = prConfirmResultSchema.parse(confirmComment);

    expect(result.cycle).toBeNull();
    expect(result.mergeSha).toBeNull();
  });
});
