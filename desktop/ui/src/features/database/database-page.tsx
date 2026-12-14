import type { SelectedProject } from '@/features/project-selection';
import { ProjectPageFrame } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';

import { DatabaseWorkspace } from './components/database-workspace';

/**
 * O banco que as IDEs consultam pelo Spock. O endereço, o usuário e a senha são digitados aqui e ficam só neste
 * computador; o projeto e o Git recebem apenas a declaração, sem credencial.
 */
export function DatabasePage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  return (
    <ProjectPageFrame project={project} title="Banco de dados" meta="Engenharia">
      {(selected) => <DatabaseWorkspace client={client} project={selected} />}
    </ProjectPageFrame>
  );
}
