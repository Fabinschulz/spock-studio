import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import {
  labelOfItem,
  PROJECT_WORKSPACE_PANEL,
  Workspace,
  WorkspaceList,
  WorkspacePanel,
  WorkspaceStatusLine
} from '@/shared/components';
import { useState } from 'react';

import {
  architectureAreaGroups,
  DEFAULT_ARCHITECTURE_AREA,
  type ArchitectureAreaId
} from '../../domain/architecture-areas';
import { architectureStatusText } from '../../domain/workspace-status';
import { useArchitecture, useModernization } from '../../hooks/use-architecture';
import { ModernizationSection } from '../modernization/modernization-section';
import { ParitySection } from '../parity/parity-section';
import { AnalysisSection } from './architecture-analysis-section';
import { AssessmentSection } from './architecture-assessment-section';

interface ArchitectureWorkspaceProps {
  client: EngineClient;
  project: SelectedProject;
}

/**
 * Arquitetura como área de trabalho: as áreas numa lista ao lado e o painel da escolhida no centro. A arquitetura e o plano de
 * modernização são lidos uma vez aqui, para a lista dizer o que há em cada um; nada neste painel muda o código.
 */
export function ArchitectureWorkspace({ client, project }: ArchitectureWorkspaceProps) {
  const [area, setArea] = useState<ArchitectureAreaId>(DEFAULT_ARCHITECTURE_AREA);
  const architecture = useArchitecture(client, project.projectId);
  const modernization = useModernization(client, project.projectId);
  const groups = architectureAreaGroups(
    architecture.status === 'ready' ? architecture.value : null,
    modernization.status === 'ready' ? modernization.value : null
  );

  return (
    <Workspace
      title="Arquitetura"
      section={labelOfItem(groups, area)}
      meta={project.displayName}
      status={
        <WorkspaceStatusLine state={architecture.status}>
          {architecture.status === 'ready' ? architectureStatusText(architecture.value) : null}
        </WorkspaceStatusLine>
      }
      sidebarLabel="Áreas de arquitetura"
      panelKey={PROJECT_WORKSPACE_PANEL}
      sidebar={
        <WorkspaceList
          label="Áreas de arquitetura"
          groups={groups}
          value={area}
          onChange={(id) => setArea(id as ArchitectureAreaId)}
        />
      }
    >
      <WorkspacePanel>
        {area === 'assessment' ? <AssessmentSection architecture={architecture} /> : null}
        {area === 'analysis' ? <AnalysisSection architecture={architecture} /> : null}
        {area === 'modernization' ? (
          <ModernizationSection client={client} projectId={project.projectId} modernization={modernization} />
        ) : null}
        {area === 'parity' ? <ParitySection client={client} projectId={project.projectId} /> : null}
      </WorkspacePanel>
    </Workspace>
  );
}
