import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { labelOfItem, Workspace, WorkspaceList, WorkspacePanel } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';
import { useNavigate } from 'react-router';

import {
  DEFAULT_HARNESS_AREA,
  generalAreaGroups,
  harnessAreaGroups,
  type HarnessAreaId
} from '../../domain/harness-areas';
import { useHarnessStatus, type HarnessStatusResource } from '../../hooks/use-harness-status';
import { CatalogLibrary } from '../catalog/catalog-library';
import { HarnessSection } from './harness-section';
import { McpSection } from '../mcp/mcp-section';
import { PolicySection } from './policy-section';
import { RevisionsSection } from './revisions-section';

interface HarnessWorkspaceProps {
  client: EngineClient;
  /** Sem projeto aberto só há o que não depende dele: o catálogo geral e a política do hook. */
  project: SelectedProject | null;
  initialArea?: HarnessAreaId;
}

/**
 * Regras e assistentes como área de trabalho: as áreas numa lista ao lado e o painel da escolhida no centro. Só ler vive
 * aqui; mudar o Harness é pela jornada Configurar, que fica à mão no cabeçalho.
 */
export function HarnessWorkspace({ client, project, initialArea = DEFAULT_HARNESS_AREA }: HarnessWorkspaceProps) {
  return project ? (
    <ProjectHarness client={client} project={project} initialArea={initialArea} />
  ) : (
    <GeneralCatalog client={client} />
  );
}

function ProjectHarness({
  client,
  project,
  initialArea
}: {
  client: EngineClient;
  project: SelectedProject;
  initialArea: HarnessAreaId;
}) {
  const [area, setArea] = useState(initialArea);
  const harness = useHarnessStatus(client, project.projectId);
  const status = harness.status === 'ready' ? harness.value : null;
  const groups = harnessAreaGroups(status);

  return (
    <Workspace
      title="Regras e assistentes"
      section={labelOfItem(groups, area)}
      meta={`Inteligência (${project.displayName})`}
      actions={<ConfigureButton />}
      sidebarLabel="Áreas de regras e assistentes"
      panelKey="harness"
      sidebar={
        <WorkspaceList
          label="Áreas de regras e assistentes"
          groups={groups}
          value={area}
          onChange={(id) => setArea(id as HarnessAreaId)}
        />
      }
    >
      <WorkspacePanel>
        <AreaPanel area={area} client={client} projectId={project.projectId} harness={harness} />
      </WorkspacePanel>
    </Workspace>
  );
}

function GeneralCatalog({ client }: { client: EngineClient }) {
  const [area, setArea] = useState<'library' | 'policy'>('library');

  return (
    <Workspace
      title="Regras e assistentes"
      meta="Inteligência"
      sidebarLabel="Áreas de regras e assistentes"
      panelKey="harness"
      sidebar={
        <WorkspaceList
          label="Áreas de regras e assistentes"
          groups={generalAreaGroups()}
          value={area}
          onChange={(id) => setArea(id === 'policy' ? 'policy' : 'library')}
        />
      }
    >
      <WorkspacePanel>
        {area === 'policy' ? <PolicySection client={client} /> : <CatalogLibrary client={client} projectId={null} />}
      </WorkspacePanel>
    </Workspace>
  );
}

function ConfigureButton() {
  const navigate = useNavigate();
  return (
    <Button type="button" variant="outlined" size="small" onClick={() => void navigate(pathTo('configure'))}>
      Configurar
    </Button>
  );
}

function AreaPanel({
  area,
  client,
  projectId,
  harness
}: {
  area: HarnessAreaId;
  client: EngineClient;
  projectId: string;
  harness: HarnessStatusResource;
}) {
  switch (area) {
    case 'components':
      return <HarnessSection harness={harness} />;
    case 'revisions':
      return <RevisionsSection client={client} projectId={projectId} />;
    case 'library':
      return <CatalogLibrary client={client} projectId={projectId} />;
    case 'mcp':
      return <McpSection client={client} projectId={projectId} />;
    case 'policy':
      return <PolicySection client={client} />;
  }
}
