import type { IntegrationApi } from '@/features/integrations';
import type { SelectedProject } from '@/features/project-selection';
import { ResourceView, labelOfItem, Workspace, WorkspaceList, WorkspacePanel } from '@/shared/components';
import { useState } from 'react';

import { andamentoDetails } from './andamento-journey';
import {
  DEFAULT_MANAGEMENT_AREA,
  effectiveArea,
  managementAreaGroups,
  readingOf,
  type ManagementAreaId
} from '../../domain/management-areas';
import { useManagementReading, type ManagementData } from '../../hooks/use-management-reading';
import { usePeriod } from '../../hooks/use-period';
import type { ManagementApi } from '../../service/management-api';
import { ActivitySection } from '../delivery/activity-section';
import { AttentionStrip } from './attention-strip';
import { DecisionsSection } from '../records/decisions-section';
import { FlowSection } from '../delivery/flow-section';
import { ForecastSection } from '../delivery/forecast-section';
import { LinkedRunsSection } from '../delivery/linked-runs-section';
import { MilestonesSection } from '../delivery/milestones-section';
import { NoSourcesState } from './no-sources-state';
import { NotCalculated } from './not-calculated';
import { OverviewGlance } from './overview-glance';
import { PeriodField } from './period-field';
import { RiskHistorySection } from '../records/risk-history-section';
import { RisksSection } from '../records/risks-section';
import { SourcesSection } from './sources-section';

interface ManagementWorkspaceProps {
  api: IntegrationApi;
  management: ManagementApi;
  project: SelectedProject;
}

/**
 * O andamento do projeto como área de trabalho: as áreas numa lista ao lado e o painel da escolhida no centro. O que ainda não é
 * calculado aparece dito como ausente, nunca como zero.
 */
export function ManagementWorkspace({ api, management, project }: ManagementWorkspaceProps) {
  const [weeks, setWeeks] = usePeriod();
  const [chosen, setChosen] = useState<ManagementAreaId>(DEFAULT_MANAGEMENT_AREA);
  const sources = useManagementReading(api, management, project.projectId, weeks);
  const reading = sources.status === 'ready' ? readingOf(sources.value) : null;
  const area = effectiveArea(chosen, reading);
  const groups = managementAreaGroups(reading);

  return (
    <Workspace
      title="Andamento"
      section={labelOfItem(groups, area)}
      meta={`Projetos · ${project.displayName}`}
      description="O andamento do projeto aberto a partir do que o motor sincronizou e registrou. Não é texto de modelo."
      details={andamentoDetails()}
      actions={<PeriodField weeks={weeks} onChange={setWeeks} />}
      sidebarLabel="Áreas do andamento"
      panelKey="management"
      sidebar={
        <WorkspaceList
          label="Áreas do andamento"
          groups={groups}
          value={area}
          onChange={(id) => setChosen(id as ManagementAreaId)}
        />
      }
    >
      <WorkspacePanel>
        <ResourceView
          resource={sources}
          loading="Lendo as fontes do projeto…"
          fallbackError="Não foi possível ler as fontes do projeto."
        >
          {(value) => <AreaPanel area={area} value={value} management={management} projectId={project.projectId} />}
        </ResourceView>
      </WorkspacePanel>
    </Workspace>
  );
}

interface AreaPanelProps {
  area: ManagementAreaId;
  value: ManagementData;
  management: ManagementApi;
  projectId: string;
}

/** Cada área só carrega o que as seções dela pedem. */
function AreaPanel({ area, value, management, projectId }: AreaPanelProps) {
  const { connectors, integrations, metrics, forecast, risks } = value;
  const reading = readingOf(value);
  const hasSources = integrations.length > 0;

  switch (area) {
    case 'overview':
      return hasSources ? (
        <>
          <OverviewGlance value={value} />
          <AttentionStrip attention={reading.attention} oldestReadAt={reading.oldestReadAt} />
          <ActivitySection integrations={integrations} />
          <ForecastSection forecast={forecast} connectors={connectors} />
        </>
      ) : (
        <>
          <NoSourcesState />
          <NotCalculated metrics={metrics} />
        </>
      );
    case 'deliveries':
      return (
        <>
          <FlowSection metrics={metrics} connectors={connectors} />
          <MilestonesSection management={management} projectId={projectId} />
        </>
      );
    case 'risks':
      return (
        <>
          <RisksSection risks={risks} />
          <RiskHistorySection management={management} projectId={projectId} />
        </>
      );
    case 'decisions':
      return <DecisionsSection management={management} projectId={projectId} />;
    case 'sources':
      return (
        <>
          <SourcesSection integrations={integrations} connectors={connectors} />
          <LinkedRunsSection management={management} projectId={projectId} />
          <NotCalculated metrics={metrics} />
        </>
      );
  }
}
