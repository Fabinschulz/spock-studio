import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { EmptyState, ErrorState, Page, PageSection, SkeletonList } from '@/shared/components';
import { RefreshButton } from '@/shared/components/ui/molecules';
import { pathTo } from '@/shared/routing';
import type { RunItem } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router';

import { RunDetailPanel } from './components/detail/run-detail-panel';
import { RunOutcomes } from './components/list/run-outcomes';
import { RunVerdictSeries } from './components/list/run-verdict-series';
import { RunStatsRow } from './components/list/run-stats-row';
import { RunsBoardView } from './components/list/runs-board-view';
import { RunsFilters } from './components/list/runs-filters';
import { RunsTable } from './components/list/runs-table';
import { formatListSummaryMeta } from './domain/list-summary';
import { filterRuns, hasLocalFilter } from './domain/run-filter';
import { sortRuns } from './domain/run-sort';
import {
  activeFilters,
  filterSignature,
  kindsToRead,
  ALL,
  nextSort,
  NO_FILTERS,
  type RunSortColumn
} from './domain/runs-view';
import { useNow } from './hooks/use-now';
import { useRunList } from './hooks/use-run-list';
import { useRunOutcomes } from './hooks/use-run-outcomes';
import { useRunsView } from './hooks/use-runs-view';
import styles from './runs-page.module.scss';

const NONE: RunItem[] = [];

/** É leitura: abrir uma execução nunca dispara, reverte nem valida nada. */
export function RunsPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const navigate = useNavigate();
  const [view, update] = useRunsView();
  const [opened, setOpened] = useState<RunItem | null>(null);
  const now = useNow();

  const scoped = view.onlyProject && project !== null;
  const kinds = kindsToRead(view);
  const {
    state: list,
    loadMore,
    reload
  } = useRunList(client, {
    projectId: scoped ? project.projectId : null,
    kinds,
    state: view.state === ALL ? null : view.state
  });

  // O gráfico lê a agregação do motor para o mesmo projeto, tipo e período; com um estado escolhido não há o que comparar e nada é lido.
  const outcomes = useRunOutcomes(client, {
    projectId: scoped ? project.projectId : null,
    kinds,
    period: view.period,
    enabled: view.state === ALL
  });
  const refresh = () => {
    void reload();
    outcomes.reload();
  };

  // Tipo e estado perguntam ao motor; período, efeito e busca valem só sobre o que já veio (e quem ainda não veio não entra).
  const loaded = list.status === 'ready' ? list.runs : NONE;
  const shown = useMemo(
    () => sortRuns(filterRuns(loaded, view, now), { column: view.sort, direction: view.direction }, now),
    [loaded, view, now]
  );
  const filtered = activeFilters(view, project?.displayName ?? null).length > 0;
  const onSort = (column: RunSortColumn) => update(nextSort(view, column));

  return (
    <Page
      width="wide"
      title="Central de execuções"
      meta={list.status === 'ready' ? `Projetos · ${formatListSummaryMeta(list.summary)}` : 'Projetos'}
      description={scoped ? `Histórico de ${project.displayName}.` : 'Histórico nos projetos autorizados.'}
      details="Abrir uma execução nunca dispara, reverte nem valida nada: aqui é só leitura."
      actions={<RefreshButton onClick={refresh} busy={list.status === 'loading'} />}
    >
      {list.status === 'ready' ? <RunStatsRow summary={list.summary} /> : null}
      {list.status === 'ready' ? (
        <RunOutcomes
          resource={outcomes}
          byState={view.state !== ALL}
          ignoredFilters={view.effect !== ALL || view.query.trim() !== ''}
        />
      ) : null}
      {list.status === 'ready' ? <RunVerdictSeries runs={shown} hasMore={list.nextCursor !== null} /> : null}
      <PageSection title="Histórico">
        <RunsFilters
          view={view}
          onChange={update}
          project={project}
          count={
            list.status === 'ready' && hasLocalFilter(view) && list.runs.length > 0
              ? `${shown.length} de ${list.runs.length} execuções carregadas combinam com os filtros${
                  list.nextCursor !== null ? '; as mais antigas só entram nesses filtros depois de carregadas' : ''
                }.`
              : undefined
          }
        />

        {list.status === 'loading' ? <SkeletonList label="Lendo as execuções…" metrics={3} rows={8} /> : null}
        {list.status === 'error' ? <ErrorState onRetry={reload}>{list.message}</ErrorState> : null}
        {list.status === 'ready' ? (
          <>
            {shown.length === 0 ? (
              <EmptyState
                action={
                  filtered ? (
                    <Button type="button" variant="outlined" onClick={() => update(NO_FILTERS)}>
                      Limpar filtros
                    </Button>
                  ) : (
                    <Button type="button" variant="contained" onClick={() => navigate(pathTo('engineeringRequest'))}>
                      Iniciar um pedido
                    </Button>
                  )
                }
              >
                {filtered
                  ? list.runs.length > 0
                    ? 'Nenhuma execução carregada combina com esses filtros.'
                    : 'Nenhuma execução combina com esses filtros.'
                  : 'Nenhuma execução ainda. Peça uma mudança ou configure o projeto: o acompanhamento aparece aqui.'}
              </EmptyState>
            ) : view.layout === 'board' ? (
              <>
                {list.nextCursor !== null ? (
                  <p className={styles.meta} role="status">
                    O quadro mostra só as execuções já carregadas. Use Lista ou carregue mais para ver o histórico
                    completo.
                  </p>
                ) : null}
                <RunsBoardView runs={shown} showProject={!scoped} onOpen={setOpened} />
              </>
            ) : (
              <RunsTable
                // Um filtro novo recomeça pelo teto de linhas; a ordem, não: trocá-la mantém o foco no cabeçalho.
                key={filterSignature(view)}
                runs={shown}
                showProject={!scoped}
                sort={view.sort}
                direction={view.direction}
                now={now}
                durations={list.durations}
                onSort={onSort}
                onOpen={setOpened}
              />
            )}
            {list.moreError ? <ErrorState>{list.moreError}</ErrorState> : null}
            {list.nextCursor !== null ? (
              <div className={styles.more}>
                <Button variant="outlined" onClick={loadMore} disabled={list.loadingMore}>
                  {list.loadingMore ? 'Carregando…' : 'Carregar mais'}
                </Button>
              </div>
            ) : null}
          </>
        ) : null}
      </PageSection>

      <RunDetailPanel client={client} run={opened} onClose={() => setOpened(null)} />
    </Page>
  );
}
