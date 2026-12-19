import { ProjectPageFrame, type SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';

import { KnowledgeWorkspace } from './components/knowledge/knowledge-workspace';

export function KnowledgePage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  return (
    <ProjectPageFrame project={project} title="Conhecimento" meta="Inteligência">
      {(selected) => <KnowledgeWorkspace key={selected.projectId} client={client} project={selected} />}
    </ProjectPageFrame>
  );
}
