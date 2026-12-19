import { ProjectPageFrame, type SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { ErrorState, Page, SkeletonList, TabStrip, tabId, tabPanelId, type TabStripItem } from '@/shared/components';
import { useSearchParams } from 'react-router';

import { CapabilitiesTab } from './components/capabilities/capabilities-tab';
import { GovernanceTab } from './components/governance/governance-tab';
import { IntegrationsTab } from './components/integrations/integrations-tab';
import { OverviewTab } from './components/overview/overview-tab';
import { ProjectRunsPanel } from './components/runs/run-panels';
import {
  PROJECT_TABS,
  PROJECT_TAB_LABEL,
  readProjectTab,
  writeProjectTab,
  type ProjectTab
} from './domain/project-tabs';
import { useProjectOverview } from './hooks/use-project-overview';
import { useProjectProfile } from './hooks/use-project-profile';
import styles from './project-page.module.scss';

const TABS_ID = 'projeto';
const TABS: readonly TabStripItem<ProjectTab>[] = PROJECT_TABS.map((id) => ({ id, label: PROJECT_TAB_LABEL[id] }));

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
  const profile = useProjectProfile(client, project.projectId);
  // A aba vai no endereço (`?aba=`): o link para uma aba abre nela, e voltar no histórico volta à anterior.
  const [params, setParams] = useSearchParams();
  const tab = readProjectTab(params);
  const openTab = (next: ProjectTab) => setParams(writeProjectTab(params, next));

  return (
    <Page
      title={project.displayName}
      meta={`Engenharia (${project.displayName})`}
      description={<span className={styles.path}>{project.displayPath}</span>}
      details="Resumo do projeto aberto: o que pede atenção, o que já existe, as integrações, as execuções e a governança."
      width="wide"
    >
      {overview.status === 'loading' ? <SkeletonList label="Lendo o projeto…" metrics={4} rows={5} /> : null}
      {overview.status === 'error' ? <ErrorState onRetry={overview.retry}>{overview.message}</ErrorState> : null}
      {overview.status === 'ready' ? (
        <>
          <TabStrip id={TABS_ID} aria-label="Seções do projeto" tabs={TABS} value={tab} onChange={openTab} />
          <div
            role="tabpanel"
            id={tabPanelId(TABS_ID, tab)}
            aria-labelledby={tabId(TABS_ID, tab)}
            className={styles.tabPanel}
          >
            {tab === 'overview' ? (
              <OverviewTab
                client={client}
                discovery={overview.discovery}
                runs={overview.runs}
                profile={profile}
                onOpenTab={openTab}
              />
            ) : null}
            {tab === 'capabilities' ? <CapabilitiesTab discovery={overview.discovery} /> : null}
            {tab === 'integrations' ? (
              <IntegrationsTab
                client={client}
                projectId={project.projectId}
                discovery={overview.discovery}
                profile={profile}
              />
            ) : null}
            {tab === 'runs' ? <ProjectRunsPanel runs={overview.runs} /> : null}
            {tab === 'governance' ? (
              <GovernanceTab client={client} projectId={project.projectId} discovery={overview.discovery} />
            ) : null}
          </div>
        </>
      ) : null}
    </Page>
  );
}
