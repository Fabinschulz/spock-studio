import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import {
  EmptyState,
  ErrorState,
  FilterChip,
  FilterChipRow,
  FilterToolbar,
  LoadingState,
  Page,
  PageSection,
  SearchField,
  StatusChip
} from '@/shared/components';
import { pathTo } from '@/shared/routing';
import type { RunItem } from '@/shared/schema';
import { formatEngineDate, runEffectLabel, runKindLabel } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';
import { useNavigate } from 'react-router';

import { RunDetailPanel } from './components/run-detail-panel';
import { displayState, KIND_OPTIONS, STATE_OPTIONS, stateTone } from './domain/run-labels';
import { matchesRun } from './domain/run-failure';
import { useRunList } from './hooks/use-run-list';
import styles from './runs-page.module.scss';

/** "Sem filtro". */
const ALL = 'all';
const SEARCH_ID = 'runs-search';

function formatRunsMeta(summary: { total: number; running: number; awaitingApproval: number } | null): string | undefined {
  if (!summary) return undefined;
  const parts = [
    `${summary.total} ${summary.total === 1 ? 'execução' : 'execuções'}`,
    summary.running > 0 ? `${summary.running} em andamento` : null,
    summary.awaitingApproval > 0 ? `${summary.awaitingApproval} aguardando aprovação` : null
  ].filter((part): part is string => part !== null);
  return parts.join(' · ');
}

/** É leitura: abrir uma execução nunca dispara, reverte nem valida nada. */
export function RunsPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const navigate = useNavigate();
  const [onlyProject, setOnlyProject] = useState(false);
  const [kind, setKind] = useState(ALL);
  const [state, setState] = useState(ALL);
  const [opened, setOpened] = useState<RunItem | null>(null);
  const [search, setSearch] = useState('');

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
      title="Execuções"
      meta={list.status === 'ready' ? formatRunsMeta(list.summary) : undefined}
      description={
        scoped
          ? `${project.displayName}: tudo o que o Spock Studio executou neste projeto.`
          : 'Tudo o que o Spock Studio executou nos projetos que você autorizou.'
      }
    >
      <PageSection title="Histórico">
        <FilterToolbar
          search={
            <SearchField
              id={SEARCH_ID}
              label="Buscar nas execuções"
              placeholder="Tipo, estado ou motivo"
              density="compact"
              value={search}
              onChange={(event) => setSearch(event.target.value)}
            />
          }
        >
          {project ? (
            <FilterChipRow aria-label="Filtrar por projeto">
              <FilterChip
                label="Todos os projetos"
                selected={!onlyProject}
                onClick={() => setOnlyProject(false)}
              />
              <FilterChip
                label={`Só ${project.displayName}`}
                selected={onlyProject}
                onClick={() => setOnlyProject(true)}
              />
            </FilterChipRow>
          ) : null}
          <FilterChipRow aria-label="Filtrar por tipo">
            <FilterChip label="Todos os tipos" selected={kind === ALL} onClick={() => setKind(ALL)} />
            {KIND_OPTIONS.map((option) => (
              <FilterChip
                key={option.value}
                label={option.label}
                selected={kind === option.value}
                onClick={() => setKind(option.value)}
              />
            ))}
          </FilterChipRow>
          <FilterChipRow aria-label="Filtrar por estado">
            <FilterChip label="Todos os estados" selected={state === ALL} onClick={() => setState(ALL)} />
            {STATE_OPTIONS.map((option) => (
              <FilterChip
                key={option.value}
                label={option.label}
                selected={state === option.value}
                onClick={() => setState(option.value)}
              />
            ))}
          </FilterChipRow>
        </FilterToolbar>

        {list.status === 'loading' ? <LoadingState>Lendo as execuções…</LoadingState> : null}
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
                  search.trim() === '' && kind === ALL && state === ALL && !scoped ? (
                    <Button type="button" variant="contained" onClick={() => navigate(pathTo('engineeringRequest'))}>
                      Iniciar um pedido
                    </Button>
                  ) : undefined
                }
              >
                {search.trim() !== '' && list.runs.length > 0
                  ? 'Nenhuma execução carregada combina com a busca.'
                  : kind !== ALL || state !== ALL || scoped
                    ? 'Nenhuma execução combina com esses filtros.'
                    : 'Nenhuma execução ainda. Peça uma mudança ou configure o projeto: o acompanhamento aparece aqui.'}
              </EmptyState>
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
