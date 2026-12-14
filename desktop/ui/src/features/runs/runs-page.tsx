import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import {
  EmptyState,
  ErrorState,
  FilterChip,
  FilterChipRow,
  FilterToolbar,
  Page,
  PageSection,
  SearchField,
  SkeletonList,
  StatusChip
} from '@/shared/components';
import { pathTo } from '@/shared/routing';
import type { RunItem } from '@/shared/schema';
import { formatEngineDate, runEffectLabel, runKindLabel } from '@/shared/utils';
import { Button, ReloadCircleIcon, SelectField } from '@mariliz/ui-kit';
import { useState } from 'react';
import { useNavigate } from 'react-router';

import { RunDetailPanel } from './components/run-detail-panel';
import { RunStatsRow } from './components/run-stats-row';
import { RunsBoardView } from './components/runs-board-view';
import { displayState, KIND_OPTIONS, STATE_OPTIONS, stateTone } from './domain/run-labels';
import { formatListSummaryMeta } from './domain/list-summary';
import { matchesRun } from './domain/run-failure';
import { useRunList } from './hooks/use-run-list';
import styles from './runs-page.module.scss';

/** "Sem filtro". */
const ALL = 'all';
const SEARCH_ID = 'runs-search';
const KIND_CHOICES = [{ label: 'Todos os tipos', value: ALL }, ...KIND_OPTIONS];
const STATE_CHOICES = [{ label: 'Todos os estados', value: ALL }, ...STATE_OPTIONS];

type RunsView = 'list' | 'board';

/** É leitura: abrir uma execução nunca dispara, reverte nem valida nada. */
export function RunsPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const navigate = useNavigate();
  const [onlyProject, setOnlyProject] = useState(false);
  const [kind, setKind] = useState(ALL);
  const [state, setState] = useState(ALL);
  const [opened, setOpened] = useState<RunItem | null>(null);
  const [search, setSearch] = useState('');
  const [view, setView] = useState<RunsView>('list');

  const scoped = onlyProject && project !== null;
  const {
    state: list,
    loadMore,
    reload
  } = useRunList(client, {
    projectId: scoped ? project.projectId : null,
    kind: kind === ALL ? null : kind,
    state: state === ALL ? null : state
  });

  // A busca é sobre o que já veio do motor: o filtro de tipo e de estado pergunta ao motor, a busca de texto não.
  const shown = list.status === 'ready' ? list.runs.filter((run) => matchesRun(run, search)) : [];

  return (
    <Page
      width="wide"
      title="Central de execuções"
      meta={
        list.status === 'ready' ? `Operações · ${formatListSummaryMeta(list.summary)}` : 'Operações'
      }
      description={
        scoped ? `Histórico de ${project.displayName}.` : 'Histórico nos projetos autorizados.'
      }
      details="Abrir uma execução nunca dispara, reverte nem valida nada: aqui é só leitura."
      actions={
        <Button
          type="button"
          variant="outlined"
          color="inherit"
          size="small"
          aria-label="Atualizar"
          onClick={() => void reload()}
          disabled={list.status === 'loading'}
        >
          <ReloadCircleIcon fontSize="small" aria-hidden="true" />
        </Button>
      }
    >
      {list.status === 'ready' ? <RunStatsRow summary={list.summary} /> : null}
      <PageSection title="Histórico">
        <FilterToolbar
          search={
            <SearchField
              id={SEARCH_ID}
              label="Buscar nas execuções"
              placeholder="Nome, motivo, projeto ou estado"
              density="compact"
              value={search}
              onChange={(event) => setSearch(event.target.value)}
            />
          }
        >
          <FilterChipRow aria-label="Modo de visualização">
            <FilterChip label="Lista" selected={view === 'list'} onClick={() => setView('list')} />
            <FilterChip label="Quadro" selected={view === 'board'} onClick={() => setView('board')} />
          </FilterChipRow>
          {project ? (
            <FilterChipRow aria-label="Filtrar por projeto">
              <FilterChip label="Todos os projetos" selected={!onlyProject} onClick={() => setOnlyProject(false)} />
              <FilterChip
                label={`Só ${project.displayName}`}
                selected={onlyProject}
                onClick={() => setOnlyProject(true)}
              />
            </FilterChipRow>
          ) : null}
          {/* Onze tipos e nove estados em chips ocupavam quatro fileiras; uma lista por filtro cabe em uma. */}
          <div className={styles.filters}>
            <SelectField
              label="Tipo"
              size="small"
              fullWidth={false}
              value={kind}
              onChange={(event) => setKind(String(event.target.value))}
              options={KIND_CHOICES}
            />
            <SelectField
              label="Estado"
              size="small"
              fullWidth={false}
              value={state}
              onChange={(event) => setState(String(event.target.value))}
              options={STATE_CHOICES}
            />
          </div>
        </FilterToolbar>

        {list.status === 'loading' ? <SkeletonList label="Lendo as execuções…" metrics={3} rows={8} /> : null}
        {list.status === 'error' ? <ErrorState onRetry={reload}>{list.message}</ErrorState> : null}
        {list.status === 'ready' ? (
          <>
            {search.trim() !== '' && list.runs.length > 0 ? (
              <p className={styles.meta} role="status">
                {shown.length} de {list.runs.length} execuções carregadas combinam com a busca
                {list.nextCursor !== null ? '; as mais antigas só entram na busca depois de carregadas' : ''}.
              </p>
            ) : null}
            {shown.length === 0 ? (
              <EmptyState
                action={
                  search.trim() !== '' || kind !== ALL || state !== ALL || scoped ? (
                    <Button
                      type="button"
                      variant="outlined"
                      onClick={() => {
                        setSearch('');
                        setKind(ALL);
                        setState(ALL);
                        setOnlyProject(false);
                      }}
                    >
                      Limpar filtros
                    </Button>
                  ) : (
                    <Button type="button" variant="contained" onClick={() => navigate(pathTo('engineeringRequest'))}>
                      Iniciar um pedido
                    </Button>
                  )
                }
              >
                {search.trim() !== '' && list.runs.length > 0
                  ? 'Nenhuma execução carregada combina com a busca.'
                  : kind !== ALL || state !== ALL || scoped
                    ? 'Nenhuma execução combina com esses filtros.'
                    : 'Nenhuma execução ainda. Peça uma mudança ou configure o projeto: o acompanhamento aparece aqui.'}
              </EmptyState>
            ) : view === 'board' ? (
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
              <ul className={styles.rows} aria-label="Execuções">
                {shown.map((run) => (
                  <li key={run.runId} className={styles.rowItem}>
                    <RunRow run={run} showProject={!scoped} onOpen={() => setOpened(run)} />
                  </li>
                ))}
              </ul>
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

function RunRow({ run, showProject, onOpen }: { run: RunItem; showProject: boolean; onOpen: () => void }) {
  const effect = runEffectLabel(run);
  return (
    <button type="button" className={styles.row} onClick={onOpen} aria-haspopup="dialog">
      <span className={styles.rowMain}>
        <span className={styles.itemTitle}>{runKindLabel(run.kind)}</span>
        {showProject ? <span className={styles.meta}> · {run.projectName}</span> : null}
        {effect ? <span className={styles.meta}> · {effect}</span> : null}
      </span>
      <span className={styles.rowEnd}>
        <StatusChip tone={stateTone(run)}>{displayState(run)}</StatusChip>
        <span className={styles.meta}>{formatEngineDate(run.startedAt)}</span>
      </span>
    </button>
  );
}
