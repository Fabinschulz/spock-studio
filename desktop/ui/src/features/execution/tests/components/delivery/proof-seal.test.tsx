import type { TaskPullRequest } from '@/shared/schema';
import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { ProofSeal } from '../../../components/delivery/proof-seal';
import { pr } from '../../support/run-guide-fixtures';

const proven = (over: Partial<TaskPullRequest> = {}) =>
  pr({
    headSha: 'abc1234',
    review: {
      reviewId: 'rev-00000000000a',
      verdict: 'approved',
      headCommit: 'abc12340123456789abcdef0123456789abcdef0',
      createdAt: '2026-12-10T11:00:00+00:00',
      matchesHead: true,
      deliveryDecision: null
    },
    checks: { read: true, total: 2, passed: 2, failed: 0, running: 0, combinedStatus: null },
    ...over
  });

describe('ProofSeal', () => {
  it('mostra Comprovado com os números lidos, a revisão da ponta e a ressalva da sincronização', () => {
    render(<ProofSeal pullRequest={proven()} />);

    const seal = screen.getByRole('region', { name: 'Comprovação da entrega' });
    expect(seal).toHaveTextContent('Comprovado: 2 de 2 checagens');
    expect(seal).toHaveTextContent('Revisão de código da ponta abc1234: aprovada.');
    expect(seal).toHaveTextContent('Conforme a última sincronização: o PR foi atualizado');
    expect(seal.querySelector('[data-actor="proven"]')).not.toBeNull();
  });

  it.each<[string, TaskPullRequest | null]>([
    ['sem PR', null],
    ['sem checagens lidas', proven({ checks: null })],
    [
      'checagem rodando',
      proven({ checks: { read: true, total: 2, passed: 1, failed: 0, running: 1, combinedStatus: null } })
    ],
    [
      'checagem falhando',
      proven({ checks: { read: true, total: 2, passed: 1, failed: 1, running: 0, combinedStatus: null } })
    ],
    [
      'nenhuma checagem',
      proven({ checks: { read: true, total: 0, passed: 0, failed: 0, running: 0, combinedStatus: null } })
    ],
    ['revisão de outro commit', proven({ review: null })]
  ])('não mostra nada: %s', (_name, pullRequest) => {
    const { container } = render(<ProofSeal pullRequest={pullRequest} />);

    expect(container).toBeEmptyDOMElement();
    expect(screen.queryByText(/Comprovado/)).not.toBeInTheDocument();
  });
});
