import { ProjectPageFrame, type SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';

import { HarnessWorkspace } from './components/harness/harness-workspace';

export function HarnessPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  return (
    <ProjectPageFrame project={project} title="Regras e assistentes" meta="Inteligência">
      {(selected) => <HarnessWorkspace key={selected.projectId} client={client} project={selected} />}
    </ProjectPageFrame>
  );
}
