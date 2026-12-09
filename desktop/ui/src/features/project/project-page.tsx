import { ProjectPageFrame, type SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import {
  Disclosure,
  EmptyState,
  ErrorState,
  MetricGrid,
  MetricItem,
  Page,
  PageSection,
  SkeletonList,
  StatusChip,
  SurfaceCard
} from '@/shared/components';
import { executionPath, pathTo } from '@/shared/routing';
import type { Discovery, RunSummary } from '@/shared/schema';
import { formatRecentDateTime, runKindLabel } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { Link, useNavigate } from 'react-router';

import { OverviewNextStepBanner } from './components/overview-next-step';
import { PermissionRulesSection } from './components/permission-rules-section';
import { ProfileSection } from './components/profile-section';
import { overviewNextStep } from './domain/next-step';
import { runRowText } from './domain/run-labels';
import { useProjectOverview } from './hooks/use-project-overview';
import styles from './project-page.module.scss';

const INVENTORY_ROWS: readonly [string, keyof Discovery['inventory'], string][] = [
  ['Agentes', 'agents', 'Assistentes de IA'],
  ['Skills', 'skills', 'Instruções prontas'],
  ['Regras', 'rules', 'Regras do projeto'],
  ['Hooks', 'hooks', 'Checagens automáticas'],
  ['MCP', 'mcpServers', 'Conexões com ferramentas'],
  ['Evals', 'evals', 'Testes automáticos']
];

const MORE_LINKS: readonly { to: string; title: string; blurb: string }[] = [
  {
    to: pathTo('projectHarness'),
    title: 'Regras e assistentes',
    blurb: 'Harness aplicado, conferido no disco, e revisões.'
  },
  {
    to: pathTo('projectKnowledge'),
    title: 'Conhecimento',
    blurb: 'O que os agentes podem ler e o que fica de fora.'
  },
  {
    to: pathTo('projectArchitecture'),
    title: 'Arquitetura',
    blurb: 'O que o código é hoje e a avaliação do agente.'
  },
  {
    to: pathTo('projectDatabase'),
    title: 'Banco de dados',
    blurb: 'Consulta nas IDEs, com a senha só neste computador.'
  }
];

/** O Harness aplicado e o conhecimento têm tela própria, para esta não virar um relatório sem fim. */
export function ProjectPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  return (
    <ProjectPageFrame project={project} title="Resumo do projeto">
      {(selected) => <ProjectOverview client={client} project={selected} />}
    </ProjectPageFrame>
  );
}

function countManaged(discovery: Discovery): number {
  return INVENTORY_ROWS.reduce(
    (total, [, key]) => total + discovery.inventory[key].filter((item) => item.managed).length,
    0
  );
}

function ProjectOverview({ client, project }: { client: EngineClient; project: SelectedProject }) {
  const overview = useProjectOverview(client, project.projectId);
  const nextStep =
    overview.status === 'ready' ? overviewNextStep(countManaged(overview.discovery), overview.runs.length) : null;

  return (
    <Page
      title={project.displayName}
      description={<span className={styles.path}>{project.displayPath}</span>}
      width="wide"
    >
      {overview.status === 'loading' ? <SkeletonList label="Lendo o projeto…" metrics={4} rows={5} /> : null}
      {overview.status === 'error' ? <ErrorState onRetry={overview.retry}>{overview.message}</ErrorState> : null}
      {overview.status === 'ready' ? (
        <>
          {nextStep ? <OverviewNextStepBanner step={nextStep} /> : null}
          <OverviewMetrics discovery={overview.discovery} runs={overview.runs.length} />
          <ProfileSection client={client} projectId={project.projectId} />
          <InventorySection discovery={overview.discovery} />
          <PageSection title="Execuções" description="Pedidos e configurações recentes deste projeto.">
            <RunsSection runs={overview.runs} />
          </PageSection>
          <PermissionRulesSection client={client} projectId={project.projectId} />
        </>
      ) : null}
      <MoreSection />
    </Page>
  );
}

function OverviewMetrics({ discovery, runs }: { discovery: Discovery; runs: number }) {
  const managed = countManaged(discovery);
  const total = INVENTORY_ROWS.reduce((sum, [, key]) => sum + discovery.inventory[key].length, 0);
  const { git, stacks } = discovery;

  return (
    <MetricGrid aria-label="Resumo rápido">
      <MetricItem label="Capacidades" value={total} hint={`${managed} gerenciadas pelo Spock`} />
      <MetricItem label="Execuções" value={runs} hint={runs === 0 ? 'Nenhuma ainda' : 'Na lista abaixo'} />
      <MetricItem
        label="Git"
        value={git.isRepository ? 'Repositório' : 'Sem git'}
        hint={
          git.isRepository
            ? git.hasUncommittedChanges
              ? 'Há mudanças locais'
              : 'Sem mudanças locais'
            : 'Pasta sem repositório'
        }
        tone={git.isRepository && git.hasUncommittedChanges ? 'warning' : 'neutral'}
      />
      <MetricItem
        label="Tecnologias"
        value={stacks.length}
        hint={stacks.length === 0 ? 'Nenhuma detectada' : stacks.map((stack) => stack.name).join(', ')}
      />
    </MetricGrid>
  );
}

function MoreSection() {
  return (
    <Disclosure summary="Mais sobre o projeto">
      <ul className={styles.moreLinks} aria-label="Mais sobre o projeto">
        {MORE_LINKS.map((link) => (
          <li key={link.to}>
            <Link to={link.to} title={link.blurb}>
              {link.title}
            </Link>
          </li>
        ))}
      </ul>
    </Disclosure>
  );
}

function InventorySection({ discovery }: { discovery: Discovery }) {
  return (
    <PageSection title="O que já existe">
      <Disclosure summary="Ver o inventário do Harness e das ferramentas">
        <ul className={styles.inventoryGrid} aria-label="O que já existe">
          {INVENTORY_ROWS.map(([label, key, hint]) => {
            const items = discovery.inventory[key];
            const unmanaged = items.some((item) => !item.managed);
            return (
              <li key={key}>
                <SurfaceCard className={styles.inventoryCard}>
                  <div className={styles.inventoryHead}>
                    <h3 className={styles.inventoryTitle}>{label}</h3>
                    <StatusChip tone={items.length === 0 ? 'neutral' : unmanaged ? 'warning' : 'success'}>
                      {items.length > 0 ? items.length : 'nenhum'}
                      {unmanaged ? ' · não gerenciado' : ''}
                    </StatusChip>
                  </div>
                  <p className={styles.inventoryHint}>{hint}</p>
                  {items.length > 0 ? (
                    <p className={styles.inventoryNames}>{items.map((item) => item.name).join(', ')}</p>
                  ) : (
                    <p className={styles.inventoryNames}>Nada neste tipo.</p>
                  )}
                </SurfaceCard>
              </li>
            );
          })}
        </ul>
      </Disclosure>
    </PageSection>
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
          Peça uma mudança ou configure o projeto: o acompanhamento aparece aqui.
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
