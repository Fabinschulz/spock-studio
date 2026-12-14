import { render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { ApprovalQueue } from './approval-queue';

const run = (runId: string, state: string) => ({
  runId,
  projectId: 'p-1',
  projectName: 'loja-api',
  kind: 'validate',
  state,
  startedAt: '2026-11-20T10:00:00Z',
  finishedAt: null,
  live: false,
  interrupted: false,
  changesApplied: false,
  reverted: false,
  canRevert: false,
  revertsRunId: null,
  error: null,
  operations: 0,
  pending: 0,
  notApplied: 0,
  tokens: null
});

describe('ApprovalQueue', () => {
  it('lista execuções que esperam a pessoa e liga Para revisar', () => {
    render(
      <MemoryRouter>
        <ApprovalQueue tasks={[run('r-1', 'awaiting_approval'), run('r-2', 'requires_intervention')]} />
      </MemoryRouter>
    );

    const section = screen.getByRole('region', { name: 'Fila de aprovação' });
    expect(within(section).getByRole('link', { name: 'Ver tudo' })).toHaveAttribute('href', '/para-revisar');
    expect(within(section).getAllByRole('link', { name: 'Revisar' })).toHaveLength(2);
  });

  it('sem pendências, não ocupa espaço', () => {
    const { container } = render(
      <MemoryRouter>
        <ApprovalQueue tasks={[run('r-1', 'completed')]} />
      </MemoryRouter>
    );

    expect(container).toBeEmptyDOMElement();
  });
});
