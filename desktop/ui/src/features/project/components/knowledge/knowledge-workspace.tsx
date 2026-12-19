import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import {
  AppIcon,
  LoadingState,
  labelOfItem,
  PROJECT_WORKSPACE_PANEL,
  Workspace,
  WorkspaceList,
  WorkspacePanel,
  WorkspaceStatusLine
} from '@/shared/components';
import { Button } from '@mariliz/ui-kit';
import { lazy, Suspense, useState } from 'react';

import { DEFAULT_AREA, knowledgeAreaGroups, type KnowledgeAreaId } from '../../domain/knowledge-areas';
import { knowledgeStatusText } from '../../domain/workspace-status';
import { useKnowledgeIndex } from '../../hooks/use-knowledge-index';
import { KnowledgeFindPanel } from '../find/knowledge-find-panel';
import { ContextDeliveriesSection } from './context-deliveries-section';
import { DecisionsPanel, ExternalPanel, FilesPanel, MapPanel } from './knowledge-index-panels';
import { OverviewPanel } from './knowledge-overview-panel';
import { KnowledgeRegistrySection } from './knowledge-registry-section';
import { SharedLibrarySection } from '../shared-library/shared-library-section';

// A área Busca traz a biblioteca de gráficos, que pesa: só é carregada quando a pessoa abre a área.
const SearchIntelligenceSection = lazy(() =>
  import('../search/search-intelligence-section').then((module) => ({ default: module.SearchIntelligenceSection }))
);

// As áreas que leem o índice: só nelas "Atualizar agora" faz sentido, as de curadoria não dependem dele.
const INDEX_AREAS: readonly KnowledgeAreaId[] = ['overview', 'files', 'map', 'external', 'decisions'];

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
      meta={project.displayName}
      actions={
        INDEX_AREAS.includes(area) && index.knowledge.status !== 'loading' ? (
          <Button
            type="button"
            variant="contained"
            startIcon={<AppIcon name="refresh" />}
            disabled={index.refreshing}
            onClick={index.refresh}
          >
            {index.refreshing ? 'Atualizando o índice…' : 'Atualizar agora'}
          </Button>
        ) : undefined
      }
      status={
        <WorkspaceStatusLine state={index.knowledge.status}>
          {knowledge ? knowledgeStatusText(knowledge) : null}
        </WorkspaceStatusLine>
      }
      sidebarLabel="Áreas do conhecimento"
      panelKey={PROJECT_WORKSPACE_PANEL}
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
    case 'find':
      return <KnowledgeFindPanel client={client} projectId={projectId} onOpenArea={onOpenArea} />;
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
      return <DecisionsPanel index={index} client={client} projectId={projectId} />;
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
