import type { EngineClient } from '@/shared/api';
import type { PreparedWorkspace, ProjectHarness } from '@/shared/schema';
import type { ReactNode } from 'react';

import { useExecutionIntelligence } from '../../hooks/use-execution-intelligence';
import { useRepositoryPreparation } from '../../hooks/use-repository-preparation';
import type { TaskEnvironmentState } from '../../hooks/use-task-environment';
import { RepositoryPreparationCard } from './repository-preparation-card';

interface RepositoryPreparationProps {
  client: EngineClient;
  projectId: string | null;
  /** O texto da tarefa: com ele o motor acha, entre os projetos que o Spock já conhece, o que combina. */
  hint: string;
  branch: string;
  briefFor: (workspacePath: string | null, baseBranch: string | null) => string;
  /** O ambiente da tarefa, lido uma vez pela página e repassado também ao cartão do agente: os dois dizem a mesma coisa. */
  environment?: TaskEnvironmentState;
  /** O harness do projeto, o mesmo que o pedido ao agente usa; o cartão avisa quando o que o Configurar aplicou não está na base. */
  harness?: ProjectHarness | null;
  /** Relê o harness do projeto: o cartão pede quando a pessoa quer conferir de novo o que está na base. */
  onRecheckHarness?: () => void;
  onReady?: (workspace: PreparedWorkspace) => void;
  /** Só lê o projeto quando verdadeiro: a conferência "Antes de começar" libera a leitura. */
  enabled?: boolean;
  /** A conferência prévia, mostrada dentro do mesmo cartão para o ambiente e o que falta nele ficarem num bloco só. */
  preflight?: ReactNode;
}

/** Liga o cartão ao motor. Montado só quando a pessoa abre a entrega; ler o projeto só começa quando `enabled`. */
export function RepositoryPreparation({
  client,
  projectId,
  hint,
  branch,
  briefFor,
  environment,
  harness,
  onRecheckHarness,
  onReady,
  enabled = true,
  preflight
}: RepositoryPreparationProps) {
  const preparation = useRepositoryPreparation(client, { projectId, hint, branch, enabled, briefFor, onReady });
  // Só há o que ler quando o ambiente existe; retomar a tarefa mostra o que o agente criou nela.
  const execution = useExecutionIntelligence(client, projectId, branch, environment?.status === 'ready');

  return (
    <RepositoryPreparationCard
      state={preparation.state}
      catalog={preparation.catalog}
      workBranch={branch}
      environment={environment}
      harness={harness}
      execution={execution}
      onPrepare={(options, baseBranch) =>
        void preparation.prepare(baseBranch === undefined ? {} : { baseBranch: baseBranch || undefined }, options)
      }
      onRecheckHarness={onRecheckHarness}
      onDecide={(decision, value, options) => void preparation.decide(decision, value, options)}
      onChooseRepository={preparation.chooseRepository}
      onSearchGitHub={(query) => void preparation.searchGitHub(query)}
      preflight={preflight}
    />
  );
}
