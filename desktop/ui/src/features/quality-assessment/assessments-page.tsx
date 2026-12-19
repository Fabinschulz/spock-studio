import { ProjectPageFrame, type SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';

import { AssessmentsWorkspace } from './components/workspace/assessments-workspace';

export function AssessmentsPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  return (
    <ProjectPageFrame project={project} title="Avaliações do sistema" meta="Qualidade">
      {(selected) => <AssessmentsWorkspace key={selected.projectId} client={client} project={selected} />}
    </ProjectPageFrame>
  );
}
