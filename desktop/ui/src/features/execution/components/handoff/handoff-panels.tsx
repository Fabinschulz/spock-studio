import type { useAgentLauncher } from '@/features/terminal';
import { PREFLIGHT_FIX_PATH, PreflightCard } from '@/features/preflight';
import type { EngineClient } from '@/shared/api';
import { pathTo } from '@/shared/routing';
import type { AiTool, PreflightPurpose, ProjectHarness } from '@/shared/schema';

import { buildAgentPrompt, type HandoffInput } from '../../domain/agent-handoff';
import type { TaskEnvironmentState } from '../../hooks/use-task-environment';
import { RepositoryPreparation } from '../repository/repository-preparation';
import { AgentHandoffCard } from './agent-handoff-card';

/** Levar a tarefa ao agente é implementar e entregar o PR: a conferência prévia pede o que as duas coisas exigem. */
const PREFLIGHT_PURPOSES: readonly PreflightPurpose[] = ['implement', 'deliver_pr'];

interface HandoffPanelsProps {
  client: EngineClient;
  projectId: string;
  /** O texto do pedido, com o que o motor acha o repositório certo. */
  goal: string;
  branch: string;
  taskKey: string | null;
  /** Tudo o que o pedido ao agente leva, menos o ambiente: ele muda conforme o repositório é preparado. */
  handoffInput: HandoffInput;
  environment: TaskEnvironmentState;
  pullRequestBase: string | undefined;
  workspacePath: string | null;
  harness: ProjectHarness | null;
  agents: readonly AiTool[] | null;
  launcher: ReturnType<typeof useAgentLauncher>;
  /** A conferência "Antes de começar" libera a leitura do projeto e a entrega quando nada essencial falta (ou a pessoa escolhe seguir). */
  preflightClear: boolean;
  onPreflightChange: (clear: boolean) => void;
  onRecheckHarness: () => void;
  onReloadEnvironment: () => void;
  onHandedOff: (agentId?: string) => void;
  leaveAndReturn: (to: string) => void;
}

/** Os passos da entrega ao agente: o bloco do ambiente (conferir o que falta e preparar o repositório) e o pedido ao agente. */
export function HandoffPanels({
  client,
  projectId,
  goal,
  branch,
  taskKey,
  handoffInput,
  environment,
  pullRequestBase,
  workspacePath,
  harness,
  agents,
  launcher,
  preflightClear,
  onPreflightChange,
  onRecheckHarness,
  onReloadEnvironment,
  onHandedOff,
  leaveAndReturn
}: HandoffPanelsProps) {
  return (
    <>
      <RepositoryPreparation
        client={client}
        projectId={projectId}
        hint={goal}
        branch={branch}
        briefFor={(path, baseBranch) =>
          buildAgentPrompt({
            ...handoffInput,
            workspacePath: path,
            baseBranch: baseBranch ?? pullRequestBase ?? null
          })
        }
        environment={environment}
        harness={harness}
        onRecheckHarness={onRecheckHarness}
        onReady={onReloadEnvironment}
        enabled={preflightClear}
        preflight={
          <PreflightCard
            embedded
            client={client}
            projectId={projectId}
            purposes={PREFLIGHT_PURPOSES}
            taskKey={taskKey}
            onProceedChange={onPreflightChange}
            onRechecked={onRecheckHarness}
            onFix={(target) => leaveAndReturn(PREFLIGHT_FIX_PATH[target])}
          />
        }
      />
      {preflightClear ? (
        <>
          <AgentHandoffCard
            prompt={buildAgentPrompt({ ...handoffInput, workspacePath, baseBranch: pullRequestBase ?? null })}
            branch={branch}
            agents={agents}
            environment={environment}
            onOpenAgent={
              launcher
                ? (agentId) => {
                    launcher.launch({ projectId, branch, agentId });
                    // Abrir o agente com o pedido é levar a tarefa a ele: o PR passa a ser procurado, como ao copiar o pedido.
                    onHandedOff(agentId);
                  }
                : undefined
            }
            onHandedOff={onHandedOff}
            onConnectAgent={() => leaveAndReturn(pathTo('agentsIde'))}
            harness={harness}
            onConfigureHarness={() => leaveAndReturn(pathTo('projectHarness'))}
            onCheckDelivery={() => leaveAndReturn(pathTo('quality'))}
          />
        </>
      ) : null}
    </>
  );
}
