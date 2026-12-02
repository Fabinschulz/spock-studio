import { type SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { Disclosure, EmptyState, ErrorState, LoadingState, Page } from '@/shared/components';
import { executionPath, pathTo } from '@/shared/routing';
import type { Discovery, RunSummary } from '@/shared/schema';
import { formatRecentDateTime, runKindLabel } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { Link, useNavigate } from 'react-router';

import { PermissionRulesSection } from './components/permission-rules-section';
import { ProfileSection } from './components/profile-section';
import { runRowText } from './domain/run-labels';
import { useProjectOverview } from './hooks/use-project-overview';
import { ProjectPageFrame } from './project-page-frame';
import styles from './project-page.module.scss';

const INVENTORY_ROWS: readonly [string, keyof Discovery['inventory']][] = [
  ['Agentes (assistentes de IA)', 'agents'],
  ['Skills (instruções prontas)', 'skills'],
  ['Regras', 'rules'],
  ['Hooks (checagens automáticas)', 'hooks'],
  ['Servidores MCP (conexões com ferramentas)', 'mcpServers'],
  ['Evals (testes automáticos)', 'evals']
];

/** O Harness aplicado e o conhecimento têm tela própria, para esta não virar um relatório sem fim. */
export function ProjectPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  return (
    <ProjectPageFrame project={project} title="Resumo do projeto">
      {(selected) => <ProjectOverview client={client} project={selected} />}
    </ProjectPageFrame>
  );
}

function ProjectOverview({ client, project }: { client: EngineClient; project: SelectedProject }) {
  const overview = useProjectOverview(client, project.projectId);

  return (
    <Page title={project.displayName} description={<span className={styles.path}>{project.displayPath}</span>}>
      {overview.status === 'loading' ? <LoadingState>Lendo o projeto…</LoadingState> : null}
      {overview.status === 'error' ? <ErrorState onRetry={overview.retry}>{overview.message}</ErrorState> : null}
      {overview.status === 'ready' ? (
        <>
          <ProfileSection client={client} projectId={project.projectId} />
          <Disclosure summary="O que já existe">
            <InventorySection discovery={overview.discovery} />
          </Disclosure>
          <Disclosure summary={`Execuções${overview.runs.length > 0 ? ` (${overview.runs.length})` : ''}`}>
            <RunsSection runs={overview.runs} />
          </Disclosure>
          <Disclosure summary="Aprovações automáticas">
            <PermissionRulesSection client={client} projectId={project.projectId} />
          </Disclosure>
        </>
      ) : null}
      <Disclosure summary="Mais sobre o projeto">
        <MoreSection />
      </Disclosure>
    </Page>
  );
}

function MoreSection() {
  return (
    <ul className={styles.rows} aria-label="Mais sobre o projeto">
      <li className={styles.row}>
        <span>
          <Link to={pathTo('projectHarness')}>Regras e assistentes</Link>
          <span className={styles.meta}>
            {' '}
            · o Harness aplicado no projeto, conferido contra o disco, e as revisões
          </span>
        </span>
      </li>
      <li className={styles.row}>
        <span>
          <Link to={pathTo('projectKnowledge')}>Conhecimento</Link>
          <span className={styles.meta}> · o que os agentes podem ler do projeto e o que fica de fora</span>
        </span>
      </li>
      <li className={styles.row}>
        <span>
          <Link to={pathTo('projectArchitecture')}>Arquitetura</Link>
          <span className={styles.meta}>
            {' '}
            · o que o código é hoje e a avaliação do seu agente contra as referências
          </span>
        </span>
      </li>
      <li className={styles.row}>
        <span>
          <Link to={pathTo('projectDatabase')}>Banco de dados</Link>
          <span className={styles.meta}>
            {' '}
            · ligue um banco às IDEs, só para consulta, com a senha só neste computador
          </span>
        </span>
      </li>
    </ul>
  );
}

function InventorySection({ discovery }: { discovery: Discovery }) {
  return (
    <ul className={styles.rows} aria-label="O que já existe">
      {INVENTORY_ROWS.map(([label, key]) => {
        const items = discovery.inventory[key];
        const unmanaged = items.some((item) => !item.managed);
        return (
          <li key={key} className={styles.row}>
            <span>
              <span className={styles.rowTitle}>{label}</span>
              {items.length > 0 ? (
                <span className={styles.meta}> {items.map((item) => item.name).join(', ')}</span>
              ) : null}
            </span>
            <span className={styles.end}>
              {items.length > 0 ? items.length : 'nenhum'}
              {unmanaged ? ' · não gerenciado' : ''}
            </span>
          </li>
        );
      })}
    </ul>
  );
}

function RunsSection({ runs }: { runs: RunSummary[] }) {
  const navigate = useNavigate();

  return (
    <>
      {runs.length === 0 ? (
        <EmptyState
          title="Nenhuma execução ainda"
          action={
            <Button type="button" variant="contained" onClick={() => navigate(pathTo('engineeringRequest'))}>
              Iniciar um pedido
            </Button>
          }
        >
          Peça uma mudança ou configure o projeto — o acompanhamento aparece aqui.
        </EmptyState>
      ) : (
        <ul className={styles.rows} aria-label="Execuções">
          {runs.map((run) => (
            <li key={run.runId} className={styles.row}>
              <span>
                <Link to={executionPath(run.runId)} className={styles.rowTitle}>
                  {runKindLabel(run.kind)}
                </Link>
                <span className={styles.meta}> · {runRowText(run)}</span>
              </span>
              <span className={styles.end}>{formatRunDate(run.startedAt)}</span>
            </li>
          ))}
        </ul>
      )}
    </>
  );
}

function formatRunDate(startedAt: string): string {
  const ms = Date.parse(startedAt);
  return Number.isNaN(ms) ? startedAt : formatRecentDateTime(ms);
}
