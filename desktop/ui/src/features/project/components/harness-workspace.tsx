import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { Workspace, WorkspaceList } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';
import { useNavigate } from 'react-router';

import {
  DEFAULT_HARNESS_AREA,
  generalAreaGroups,
  harnessAreaGroups,
  type HarnessAreaId
} from '../domain/harness-areas';
import { useHarnessStatus, type HarnessStatusResource } from '../hooks/use-harness-status';
import { CatalogLibrary } from './catalog-library';
import { HarnessSection } from './harness-section';
import styles from './harness-workspace.module.scss';
import { McpSection } from './mcp-section';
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

  return (
    <Workspace
      title="Regras e assistentes"
      meta={project.displayName}
      actions={<ConfigureButton />}
      sidebarLabel="Áreas de regras e assistentes"
      panelKey="harness"
      sidebar={
        <WorkspaceList
          label="Áreas de regras e assistentes"
          groups={harnessAreaGroups(status)}
          value={area}
          onChange={(id) => setArea(id as HarnessAreaId)}
        />
      }
    >
      <div className={styles.panel}>
        <AreaPanel area={area} client={client} projectId={project.projectId} harness={harness} />
      </div>
    </Workspace>
  );
}

function GeneralCatalog({ client }: { client: EngineClient }) {
  const [area, setArea] = useState<'library' | 'policy'>('library');

  return (
    <Workspace
      title="Regras e assistentes"
      meta="Catálogo geral"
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
      <div className={styles.panel}>
        {area === 'policy' ? <PolicySection client={client} /> : <CatalogLibrary client={client} projectId={null} />}
      </div>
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
