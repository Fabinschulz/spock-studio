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
  onReady?: (workspace: PreparedWorkspace) => void;
}

/** Liga o cartão ao motor. Montado só quando a pessoa abre a entrega, então ler o projeto não custa nada antes disso. */
export function RepositoryPreparation({
  client,
  projectId,
  hint,
  branch,
  briefFor,
  onReady
}: RepositoryPreparationProps) {
  const preparation = useRepositoryPreparation(client, { projectId, hint, branch, enabled: true, briefFor, onReady });

  return (
    <RepositoryPreparationCard
      state={preparation.state}
      catalog={preparation.catalog}
      workBranch={branch}
      onPrepare={() => void preparation.prepare()}
      onDecide={(decision, value) => void preparation.decide(decision, value)}
      onChooseRepository={preparation.chooseRepository}
      onSearchGitHub={(query) => void preparation.searchGitHub(query)}
    />
  );
}
