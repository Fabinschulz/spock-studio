import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { Page } from '@/shared/components';

import { DatabaseSection } from './components/database-section';
import { ProjectPageFrame } from './project-page-frame';

/**
 * O banco que as IDEs consultam pelo Spock. O endereço, o usuário e a senha são digitados aqui e ficam só neste
 * computador; o projeto e o Git recebem apenas a declaração, sem credencial.
 */
export function DatabasePage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  return (
    <ProjectPageFrame project={project} title="Banco de dados">
      {(selected) => (
        <Page
          title="Banco de dados"
          description={`${selected.displayName}: ligue um banco às IDEs, só leitura.`}
          details="A senha fica no cofre deste computador. O projeto e o Git recebem só a declaração, sem credencial. A IDE só consulta, com limite de linhas."
        >
          <DatabaseSection client={client} projectId={selected.projectId} />
        </Page>
      )}
    </ProjectPageFrame>
  );
}
