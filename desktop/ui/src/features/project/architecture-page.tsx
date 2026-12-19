import { ProjectPageFrame, type SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';

import { ArchitectureWorkspace } from './components/architecture/architecture-workspace';

export function ArchitecturePage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  return (
    <ProjectPageFrame project={project} title="Arquitetura" meta="Engenharia">
      {(selected) => <ArchitectureWorkspace key={selected.projectId} client={client} project={selected} />}
    </ProjectPageFrame>
  );
}
