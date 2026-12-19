import { ProjectPageFrame, type SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { ErrorState, Page, PageSection, SkeletonList } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import { Link } from 'react-router';

import { InventorySection } from './components/inventory/inventory-section';
import { OverviewMetrics } from './components/overview/overview-metrics';
import { OverviewNextStepBanner } from './components/overview/overview-next-step';
import { PermissionRulesSection } from './components/overview/permission-rules-section';
import { ProfileSection } from './components/overview/profile-section';
import { RunsSection } from './components/overview/runs-section';
import { overviewNextStep } from './domain/next-step';
import { countManaged } from './domain/overview-summary';
import { useProjectOverview } from './hooks/use-project-overview';
import styles from './project-page.module.scss';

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
    <ProjectPageFrame project={project} title="Resumo do projeto" meta="Engenharia">
      {(selected) => <ProjectOverview client={client} project={selected} />}
    </ProjectPageFrame>
  );
}

function ProjectOverview({ client, project }: { client: EngineClient; project: SelectedProject }) {
  const overview = useProjectOverview(client, project.projectId);
  const nextStep =
    overview.status === 'ready' ? overviewNextStep(countManaged(overview.discovery), overview.runs.length) : null;

  return (
    <Page
      title={project.displayName}
      meta={`Engenharia (${project.displayName})`}
      description={<span className={styles.path}>{project.displayPath}</span>}
      details="Resumo do projeto aberto: inventário, perfil, execuções recentes e o próximo passo sugerido."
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
          <div className={styles.pair}>
            <RunsSection runs={overview.runs} />
            <PermissionRulesSection client={client} projectId={project.projectId} />
          </div>
        </>
      ) : null}
      <MoreSection />
    </Page>
  );
}

function MoreSection() {
  return (
    <PageSection title="Outras telas do projeto" description="Atalhos da Engenharia sem sair do projeto aberto.">
      <ul className={styles.moreNav} aria-label="Outras telas do projeto">
        {MORE_LINKS.map((link) => (
          <li key={link.to}>
            <Link to={link.to} className={styles.moreCard} aria-label={link.title} title={link.blurb}>
              <span className={styles.moreTitle} aria-hidden="true">
                {link.title}
              </span>
              <span className={styles.moreBlurb}>{link.blurb}</span>
            </Link>
          </li>
        ))}
      </ul>
    </PageSection>
  );
}
