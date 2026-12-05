import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { Page } from '@/shared/components';

import { DatabaseStudio } from './components/database-studio';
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
          title="Estúdio de banco"
          meta="Consulta · diagrama · configuração"
          description={`${selected.displayName}: explore o esquema e rode consultas de leitura, além de ligar a IDE.`}
          details="A senha fica no cofre deste computador. O projeto e o Git recebem só a declaração, sem credencial. Consultas SELECT e diagramas respeitam o teto de linhas do banco."
        >
          <DatabaseStudio client={client} projectId={selected.projectId} />
        </Page>
      )}
    </ProjectPageFrame>
  );
}
