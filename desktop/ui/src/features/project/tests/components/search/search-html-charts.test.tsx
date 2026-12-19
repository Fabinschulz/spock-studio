import executionFixture from '@contracts/fixtures/engineering/search-execution.json';
import { render, screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { searchExecutionResultEnvelopeSchema, type SearchTraceRound } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { ChannelCounts, FunnelChart } from '../../../components/search/search-charts';

const { execution } = searchExecutionResultEnvelopeSchema.parse(executionFixture);
const trace = execution.trace!;
const round = (over: Partial<SearchTraceRound>): SearchTraceRound => ({ ...trace.rounds[0]!, ...over });

describe('Busca · gráficos em HTML', () => {
  it('o funil lista cada etapa com a contagem e o que entrou ou saiu, e o resumo no rótulo', async () => {
    const { container } = render(
      <FunnelChart
        round={round({
          candidates: { lexical: 27, symbol: 0, fused: 27, injected: 0 },
          dropped: { technology: 0, perFile: 1, beyondLimit: 16 },
          returned: 10
        })}
      />
    );

    const figure = screen.getByRole('img');
    expect(figure).toHaveAccessibleName(expect.stringContaining('devolvidos, dentro do limite: 10'));
    const stages = within(figure).getAllByRole('listitem');
    expect(stages).toHaveLength(7);
    expect(stages[0]).toHaveTextContent('Achados pelo canal lexical27');
    expect(stages[5]).toHaveTextContent('Depois do teto por arquivo26saíram 1');
    await expectNoA11yViolations(container);
  });

  it('o funil explica por que não foi desenhado quando a conta não fecha', () => {
    render(<FunnelChart round={round({ returned: 9999 })} />);

    expect(screen.queryByRole('img')).not.toBeInTheDocument();
    expect(screen.getByText(/não fecham entre si no rastro/)).toBeInTheDocument();
  });

  it('os resultados por canal são uma tabela com a contagem de cada canal', async () => {
    const { container } = render(<ChannelCounts results={trace.results} />);

    const table = screen.getByRole('table');
    const rows = within(table).getAllByRole('row').slice(1);
    const counted = rows.reduce((sum, row) => sum + Number(within(row).getAllByRole('cell')[0]!.textContent), 0);
    expect(counted).toBe(trace.results.length);
    expect(within(table).getByRole('rowheader', { name: 'Lexical' })).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });
});
