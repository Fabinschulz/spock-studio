import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import { EngineError } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import type { Resource } from '@/shared/hooks';
import type { RunOutcomeSeries } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { RunOutcomes } from '../../../components/list/run-outcomes';

type Bucket = RunOutcomeSeries['buckets'][number];

const bucket = (start: string, completed = 0, completedWithLimitations = 0, failed = 0): Bucket => ({
  start,
  completed,
  completedWithLimitations,
  failed
});

function series(buckets: Bucket[], extra: Partial<RunOutcomeSeries> = {}): RunOutcomeSeries {
  const sum = (key: 'completed' | 'completedWithLimitations' | 'failed') =>
    buckets.reduce((total, item) => total + item[key], 0);
  return {
    granularity: 'day',
    utcOffsetMinutes: -180,
    totals: {
      finished: sum('completed') + sum('completedWithLimitations') + sum('failed') + (extra.outsideBuckets ?? 0),
      completed: sum('completed'),
      completedWithLimitations: sum('completedWithLimitations'),
      failed: sum('failed')
    },
    buckets,
    outsideBuckets: 0,
    ...extra
  };
}

/** Doze terminadas em quatro dias: nove concluídas, uma com ressalvas e duas com falha. */
const twelve = () =>
  series([
    bucket('2026-12-01', 3, 1),
    bucket('2026-12-02'),
    bucket('2026-12-03', 4, 0, 1),
    bucket('2026-12-04', 2, 0, 1)
  ]);

const ready = (value: RunOutcomeSeries | null): Resource<RunOutcomeSeries | null> => ({ status: 'ready', value });

function renderOutcomes(
  resource: Resource<RunOutcomeSeries | null>,
  props: { byState?: boolean; ignoredFilters?: boolean } = {}
) {
  return render(
    <AppProviders>
      <RunOutcomes
        resource={resource}
        byState={props.byState ?? false}
        ignoredFilters={props.ignoredFilters ?? false}
      />
    </AppProviders>
  );
}

describe('Evolução do resultado', () => {
  it('enquanto lê, diz que está lendo e não desenha nada', () => {
    renderOutcomes({ status: 'loading' });

    expect(screen.getByText('Evolução do resultado')).toBeVisible();
    expect(screen.queryByRole('figure')).not.toBeInTheDocument();
    expect(screen.queryByText(/Nenhuma execução terminada/)).not.toBeInTheDocument();
  });

  it('com falha na leitura mostra o erro e deixa tentar de novo', async () => {
    const reload = vi.fn();
    renderOutcomes({ status: 'error', error: new EngineError('INTERNAL', 'motor fora do ar'), reload });

    expect(screen.getByText(/motor fora do ar/)).toBeVisible();
    await userEvent.click(screen.getByRole('button', { name: /Tentar de novo/ }));
    expect(reload).toHaveBeenCalledOnce();
  });

  it('sem execução terminada no recorte diz que não há resultado para acompanhar', () => {
    renderOutcomes(ready(series([])));

    expect(screen.getByText(/Nenhuma execução terminada neste recorte/)).toBeVisible();
    expect(screen.queryByRole('figure')).not.toBeInTheDocument();
  });

  it('com menos de dez terminadas diz quantas faltam, não desenha gráfico e mostra a tabela só do que há', async () => {
    const user = userEvent.setup();
    const { container } = renderOutcomes(
      ready(series([bucket('2026-12-01', 3), bucket('2026-12-02'), bucket('2026-12-03', 1, 0, 2)]))
    );

    expect(screen.getByText(/há 6, faltam 4/)).toBeVisible();
    expect(screen.queryByRole('figure')).not.toBeInTheDocument();
    await user.click(screen.getByText('Ver em tabela'));
    const table = screen.getByRole('table', { name: /Quantas execuções terminaram de cada jeito, por dia/ });
    // O dia sem execução terminada fica fora da tabela: cabeçalho e duas linhas.
    expect(within(table).getAllByRole('row')).toHaveLength(3);
    expect(within(table).getByRole('row', { name: /03\/12\/2026/ })).toHaveTextContent('1');
    await expectNoA11yViolations(container);
  });

  it('com dez ou mais em dois dias ou mais mostra o gráfico com o resumo escrito e o que a contagem cobre', () => {
    renderOutcomes(ready(twelve()));

    expect(screen.getByRole('figure')).toHaveAccessibleName(
      /Resultado de 12 execuções terminadas por dia, de 01\/12\/2026 a 04\/12\/2026: 9 concluídas, 1 com ressalvas e 2 com falha/
    );
    expect(screen.queryByText(/faltam/)).not.toBeInTheDocument();
    expect(screen.getByText(/todas as execuções do recorte, não só as já carregadas/)).toBeVisible();
    expect(screen.queryByText(/Considera só as execuções já carregadas/)).not.toBeInTheDocument();
  });

  it('semana: o resumo e a nota dizem que a barra é uma semana e que ela começa na segunda', () => {
    renderOutcomes(ready(series([bucket('2026-11-30', 6, 0, 2), bucket('2026-12-07', 4)], { granularity: 'week' })));

    expect(screen.getByRole('figure')).toHaveAccessibleName(/por semana, de 30\/11\/2026 a 13\/12\/2026/);
    expect(screen.getByText(/a semana começa na segunda-feira/)).toBeVisible();
  });

  it('as terminadas que o teto deixou fora das barras são avisadas', () => {
    renderOutcomes(
      ready(series([bucket('2026-01-05', 5), bucket('2026-01-12', 5)], { granularity: 'week', outsideBuckets: 3 }))
    );

    expect(screen.getByText(/3 execuções terminadas de semanas mais antigas contam no recorte/)).toBeVisible();
  });

  it('com dez ou mais num dia só avisa que falta um segundo dia, em vez de uma barra única', () => {
    renderOutcomes(ready(series([bucket('2026-12-01', 12)])));

    expect(screen.getByText(/são de um dia só/)).toBeVisible();
    expect(screen.queryByRole('figure')).not.toBeInTheDocument();
  });

  it('com estado escolhido nos filtros não compara e diz como ver a evolução', () => {
    renderOutcomes(ready(null), { byState: true });

    expect(screen.getByText(/tire o filtro de estado/)).toBeVisible();
    expect(screen.queryByRole('figure')).not.toBeInTheDocument();
  });

  it('com filtro de efeito ou de busca avisa que o gráfico não os usa', () => {
    renderOutcomes(ready(twelve()), { ignoredFilters: true });

    expect(screen.getByText(/valem só para o histórico abaixo/)).toBeVisible();
  });

  it('sem esses filtros não fala deles', () => {
    renderOutcomes(ready(twelve()));

    expect(screen.queryByText(/valem só para o histórico abaixo/)).not.toBeInTheDocument();
  });

  it('o gráfico passa na checagem de acessibilidade', async () => {
    const { container } = renderOutcomes(ready(twelve()));

    await expectNoA11yViolations(container);
  });
});
