import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';

import { HarnessWorkspace } from './components/harness/harness-workspace';

/** A biblioteca é uma área de Regras e assistentes; esta rota a abre já escolhida. Sem projeto, é o catálogo geral. */
export function CatalogPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  // A chave remonta a tela ao trocar de projeto: nada de um projeto aparece, nem por um instante, em outro.
  return (
    <HarnessWorkspace
      key={project?.projectId ?? 'sem-projeto'}
      client={client}
      project={project}
      initialArea="library"
    />
  );
}
