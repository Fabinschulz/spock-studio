import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { LoadingState, labelOfItem, Workspace, WorkspaceList, WorkspacePanel } from '@/shared/components';
import { lazy, Suspense, useState } from 'react';

import { DEFAULT_AREA, knowledgeAreaGroups, type KnowledgeAreaId } from '../../domain/knowledge-areas';
import { useKnowledgeIndex } from '../../hooks/use-knowledge-index';
import { ContextDeliveriesSection } from './context-deliveries-section';
import { DecisionsPanel, ExternalPanel, FilesPanel, MapPanel } from './knowledge-index-panels';
import { OverviewPanel } from './knowledge-overview-panel';
import { KnowledgeRegistrySection } from './knowledge-registry-section';
import { SharedLibrarySection } from '../shared-library/shared-library-section';

// A área Busca traz a biblioteca de gráficos, que pesa: só é carregada quando a pessoa abre a área.
const SearchIntelligenceSection = lazy(() =>
  import('../search/search-intelligence-section').then((module) => ({ default: module.SearchIntelligenceSection }))
);

interface KnowledgeWorkspaceProps {
  client: EngineClient;
  project: SelectedProject;
}

/**
 * Conhecimento como área de trabalho: as áreas numa lista ao lado e o painel da escolhida no centro. O índice é lido uma
 * vez aqui e dividido entre as áreas dele; as demais (aprovado, biblioteca, entregas) leem o que é delas.
 */
export function KnowledgeWorkspace({ client, project }: KnowledgeWorkspaceProps) {
  const [area, setArea] = useState<KnowledgeAreaId>(DEFAULT_AREA);
  const index = useKnowledgeIndex(client, project.projectId);
  const knowledge = index.knowledge.status === 'ready' ? index.knowledge.value : null;
  const groups = knowledgeAreaGroups(knowledge);

  return (
    <Workspace
      title="Conhecimento"
      section={labelOfItem(groups, area)}
      meta={`Inteligência (${project.displayName})`}
      sidebarLabel="Áreas do conhecimento"
      panelKey="knowledge"
      sidebar={
        <WorkspaceList
          label="Áreas do conhecimento"
          groups={groups}
          value={area}
          onChange={(id) => setArea(id as KnowledgeAreaId)}
        />
      }
    >
      <WorkspacePanel>
        <AreaPanel
          area={area}
          client={client}
          projectId={project.projectId}
          projectName={project.displayName}
          index={index}
          onOpenArea={setArea}
        />
      </WorkspacePanel>
    </Workspace>
  );
}

function AreaPanel({
  area,
  client,
  projectId,
  projectName,
  index,
  onOpenArea
}: {
  area: KnowledgeAreaId;
  client: EngineClient;
  projectId: string;
  projectName: string;
  index: ReturnType<typeof useKnowledgeIndex>;
  onOpenArea: (area: KnowledgeAreaId) => void;
}) {
  switch (area) {
    case 'overview':
      return <OverviewPanel index={index} client={client} projectId={projectId} onOpenArea={onOpenArea} />;
    case 'files':
      return <FilesPanel index={index} />;
    case 'map':
      return (
        <MapPanel
          index={index}
          client={client}
          projectId={projectId}
          projectName={projectName}
          onOpenArea={onOpenArea}
        />
      );
    case 'external':
      return <ExternalPanel index={index} />;
    case 'decisions':
      return <DecisionsPanel index={index} />;
    case 'approved':
      return <KnowledgeRegistrySection client={client} projectId={projectId} />;
    case 'library':
      return <SharedLibrarySection client={client} projectId={projectId} />;
    case 'deliveries':
      return <ContextDeliveriesSection client={client} projectId={projectId} />;
    case 'search':
      return (
        <Suspense fallback={<LoadingState>Abrindo a busca…</LoadingState>}>
          <SearchIntelligenceSection key={projectId} client={client} projectId={projectId} />
        </Suspense>
      );
  }
}
