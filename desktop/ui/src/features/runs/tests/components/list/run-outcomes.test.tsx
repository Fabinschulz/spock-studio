import runListFixture from '@contracts/fixtures/runs/run-list.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';

import { AppProviders } from '@/shared/components';
import type { RunItem } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { RunOutcomes } from '../../../components/list/run-outcomes';

const base = runListFixture.runs[0] as RunItem;

const run = (index: number, state: string): RunItem => ({
  ...base,
  runId: `run-${String(index).padStart(3, '0')}`,
  state,
  interrupted: false,
  startedAt: new Date(Date.UTC(2026, 11, 1, 12, index)).toISOString()
});

const closed = (count: number) =>
  Array.from({ length: count }, (_, index) => run(index, index % 4 === 3 ? 'failed' : 'completed'));

const renderOutcomes = (runs: RunItem[], props: { byState?: boolean; hasMore?: boolean } = {}) =>
  render(
    <AppProviders>
      <RunOutcomes runs={runs} byState={props.byState ?? false} hasMore={props.hasMore ?? false} />
    </AppProviders>
  );

describe('Evolução do resultado', () => {
  it('sem execução terminada diz que não há resultado para acompanhar', () => {
    renderOutcomes([run(1, 'running')]);

    expect(screen.getByText(/Nenhuma execução terminada nas já carregadas/)).toBeVisible();
    expect(screen.queryByRole('figure')).not.toBeInTheDocument();
  });

  it('com menos de dez terminadas diz quantas faltam, não desenha gráfico e mostra a tabela do que há', async () => {
    const user = userEvent.setup();
    const { container } = renderOutcomes(closed(6));

    expect(screen.getByText(/há 6, faltam 4/)).toBeVisible();
    expect(screen.queryByRole('figure')).not.toBeInTheDocument();
    await user.click(screen.getByText('Ver em tabela'));
    const table = screen.getByRole('table', { name: /Resultado de cada execução terminada/ });
    expect(within(table).getAllByRole('row')).toHaveLength(7);
    await expectNoA11yViolations(container);
  });

  it('com dez ou mais mostra o gráfico com o resumo escrito', () => {
    renderOutcomes(closed(12));

    const chart = screen.getByRole('figure');
    expect(chart).toHaveAccessibleName(
      /Resultado de 12 execuções terminadas.*9 concluídas, 0 com ressalvas e 3 com falha/
    );
    expect(screen.queryByText(/faltam/)).not.toBeInTheDocument();
  });

  it('avisa quando só as páginas carregadas entram na leitura', () => {
    renderOutcomes(closed(12), { hasMore: true });

    expect(screen.getByText(/Considera só as execuções já carregadas/)).toBeVisible();
  });

  it('com estado escolhido nos filtros não compara e diz como ver a evolução', () => {
    renderOutcomes(closed(12), { byState: true });

    expect(screen.getByText(/tire o filtro de estado/)).toBeVisible();
    expect(screen.queryByRole('figure')).not.toBeInTheDocument();
  });
});
