import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { EmptyState, ErrorState, LoadingState, Page, PageSection, StatusChip } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import type { RunItem } from '@/shared/schema';
import { formatEngineDate, runEffectLabel, runKindLabel } from '@/shared/utils';
import { Button, SelectField, TextField } from '@mariliz/ui-kit';
import { useState } from 'react';
import { useNavigate } from 'react-router';

import { RunDetailPanel } from './components/run-detail-panel';
import { displayState, KIND_OPTIONS, STATE_OPTIONS, stateTone } from './domain/run-labels';
import { matchesRun } from './domain/run-failure';
import { useRunList } from './hooks/use-run-list';
import styles from './runs-page.module.scss';

/** "Sem filtro". Não pode ser texto vazio: num Select, o valor vazio deixa o rótulo por cima do texto. */
const ALL = 'all';

const FILTER_SX = { minWidth: '12rem' };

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
      description={
        scoped
          ? `${project.displayName} · tudo o que o Spock Studio executou neste projeto.`
          : 'Tudo o que o Spock Studio executou nos projetos que você autorizou.'
      }
    >
      <PageSection title="Histórico">
        <div className={styles.filters} role="group" aria-label="Filtros">
          <TextField
            label="Buscar nas execuções"
            type="search"
            size="small"
            className={styles.search}
            value={search}
            onChange={(event) => setSearch(event.target.value)}
            placeholder="Tipo, estado ou motivo"
          />
          {project ? (
            <SelectField
              label="Projeto"
              size="small"
              fullWidth={false}
              sx={FILTER_SX}
              value={onlyProject ? 'one' : 'all'}
              onChange={(event) => setOnlyProject(event.target.value === 'one')}
              options={[
                { label: 'Todos os projetos', value: 'all' },
                { label: `Só ${project.displayName}`, value: 'one' }
              ]}
            />
          ) : null}
          <SelectField
            label="Tipo"
            size="small"
            fullWidth={false}
            sx={FILTER_SX}
            value={kind}
            onChange={(event) => setKind(String(event.target.value))}
            options={[{ label: 'Todos os tipos', value: ALL }, ...KIND_OPTIONS]}
          />
          <SelectField
            label="Estado"
            size="small"
            fullWidth={false}
            sx={FILTER_SX}
            value={state}
            onChange={(event) => setState(String(event.target.value))}
            options={[{ label: 'Todos os estados', value: ALL }, ...STATE_OPTIONS]}
          />
        </div>

        {list.status === 'loading' ? <LoadingState>Lendo as execuções…</LoadingState> : null}
        {list.status === 'error' ? <ErrorState onRetry={reload}>{list.message}</ErrorState> : null}
        {list.status === 'ready' ? (
          <>
            {list.summary.running > 0 || list.summary.awaitingApproval > 0 ? (
              <p className={styles.meta}>
                {[
                  list.summary.running > 0 ? `${list.summary.running} em andamento` : null,
                  list.summary.awaitingApproval > 0 ? `${list.summary.awaitingApproval} aguardando aprovação` : null
                ]
                  .filter(Boolean)
                  .join(' · ')}
              </p>
            ) : null}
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
                    <Button
                      type="button"
                      variant="contained"
                      onClick={() => navigate(pathTo('engineeringRequest'))}
                    >
                      Iniciar um pedido
                    </Button>
                  ) : undefined
                }
              >
                {search.trim() !== '' && list.runs.length > 0
                  ? 'Nenhuma execução carregada combina com a busca.'
                  : kind !== ALL || state !== ALL || scoped
                    ? 'Nenhuma execução combina com esses filtros.'
                    : 'Nenhuma execução ainda. Peça uma mudança ou configure o projeto — o acompanhamento aparece aqui.'}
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
