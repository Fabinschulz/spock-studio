import type { EngineClient } from '@/shared/api';
import type { PreparedWorkspace } from '@/shared/schema';

import { useRepositoryPreparation } from '../hooks/use-repository-preparation';
import { RepositoryPreparationCard } from './repository-preparation-card';

interface RepositoryPreparationProps {
  client: EngineClient;
  projectId: string | null;
  /** O texto da tarefa: com ele o motor acha, entre os projetos que o Spock já conhece, o que combina. */
  hint: string;
  branch: string;
  briefFor: (workspacePath: string | null) => string;
  /** O ambiente da tarefa já existe: o cartão não oferece baixar submódulos nem LFS, porque retomar não baixa nada novo. */
  environmentExists?: boolean;
  onReady?: (workspace: PreparedWorkspace) => void;
}

/** Liga o cartão ao motor. Montado só quando a pessoa abre a entrega, então ler o projeto não custa nada antes disso. */
export function RepositoryPreparation({
  client,
  projectId,
  hint,
  branch,
  briefFor,
  environmentExists,
  onReady
}: RepositoryPreparationProps) {
  const preparation = useRepositoryPreparation(client, { projectId, hint, branch, enabled: true, briefFor, onReady });

  return (
    <RepositoryPreparationCard
      state={preparation.state}
      catalog={preparation.catalog}
      workBranch={branch}
      environmentExists={environmentExists}
      onPrepare={(options) => void preparation.prepare({}, options)}
      onDecide={(decision, value, options) => void preparation.decide(decision, value, options)}
      onChooseRepository={preparation.chooseRepository}
      onSearchGitHub={(query) => void preparation.searchGitHub(query)}
    />
  );
}
