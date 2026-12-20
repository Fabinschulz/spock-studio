import { usableAgents, useAiToolList } from '@/features/agents';
import { handoffRecordedIn, implementationDoneIn, recordCycleHandoff, usePipelineTask } from '@/features/pipeline-task';
import { useReadinessBlock } from '@/features/task-readiness';
import type { EngineClient } from '@/shared/api';
import { isSucceededRun } from '@/shared/schema';
import { markRunHandedOff, recallRunRequest, wasRunHandedOff } from '@/shared/utils';
import { useMemo, useState } from 'react';

import { branchFor, searchKey, taskOf } from '../domain/agent-handoff';
import type { RunView } from '../domain/run-timeline';
import { useProjectHarness } from './use-project-harness';
import { useTaskAgent } from './use-task-agent';
import { useTaskContext } from './use-task-context';
import { useTaskDelivery } from './use-task-delivery';
import { useTaskEnvironment } from './use-task-environment';

/** O motor não guarda o texto do pedido; sem a memória deste computador, o agente é avisado de que falta. */
const NO_GOAL = '(o texto do pedido não está guardado neste computador: descreva aqui o que a tarefa pede)';

/**
 * A tarefa por trás da execução e tudo o que se sabe dela depois da análise: o ciclo, o agente, o ambiente isolado e o PR.
 * O que depende de a entrega ter sido pedida (`handoffOpen`) só é lido a partir daí.
 */
export function useExecutionTask(client: EngineClient, runId: string, view: RunView | null, handoffOpen: boolean) {
  const projectId = view?.snapshot.projectId ?? null;
  const [handedNow, setHandedNow] = useState<string | null>(null);

  const request = recallRunRequest(runId);
  const goal = request?.goal ?? NO_GOAL;
  const task = taskOf(goal, request?.taskType);
  const branch = branchFor(task, runId);
  const taskKey = searchKey(task);
  // O ciclo da tarefa: lido ao abrir, ao voltar à janela e a pedido; o taskId segue no pedido ao agente.
  const cycle = usePipelineTask(client, projectId, taskKey, branch);
  const cycleTask = cycle.state.status === 'ready' ? cycle.state.result.task : null;
  // "Levada ao agente": a marca deste computador, ou o registro que o motor guardou no ciclo da tarefa (vale também para execução antiga).
  const handoffRecorded = handoffRecordedIn(cycleTask);
  // A Implementação concluída no ciclo (lida pelo Spock na branch ou declarada pelo agente) também é uma entrega ao agente: a tela
  // não pode seguir oferecendo "Implementar com o agente" para uma tarefa que o ciclo já mostra implementada.
  const cycleImplemented = implementationDoneIn(cycleTask);
  // O agente pode rodar fora do aplicativo (Claude Code, IDE, Cursor, um script): quem sabe é o motor, que lê o git da worktree, o PR da branch e os
  // avisos do agente. Só pergunta depois da análise, e a tela não depende de a pessoa ter clicado em nada.
  const analysisFinished = view !== null && isSucceededRun(view.snapshot.state);
  // A tarefa impedida (pergunta obrigatória sem resposta) não é oferecida ao agente: a tela lê a última avaliação gravada e o motor recusa de qualquer forma.
  const readiness = useReadinessBlock(client, projectId, taskKey, analysisFinished);
  const { agent } = useTaskAgent(client, projectId, branch, analysisFinished);
  const agentSeen = agent !== null && (agent.status !== 'none' || agent.pullRequest !== null);
  const implemented = cycleImplemented || agent?.status === 'completed' || (agent?.pullRequest ?? null) !== null;
  const handedOff = useMemo(
    () => handedNow === runId || wasRunHandedOff(runId) || handoffRecorded || implemented || agentSeen,
    [handedNow, runId, handoffRecorded, implemented, agentSeen]
  );
  const onHandedOff = (agentId?: string) => {
    markRunHandedOff(runId);
    setHandedNow(runId);
    if (projectId && taskKey) void recordCycleHandoff(client, projectId, taskKey, agentId ?? null);
  };

  const { state: environment, reload: reloadEnvironment } = useTaskEnvironment(
    client,
    projectId,
    branch,
    handoffOpen || handedOff
  );
  const { harness, reload: recheckHarness } = useProjectHarness(client, projectId, handoffOpen);
  const taskContext = useTaskContext(client, projectId, runId, goal, task, handoffOpen);
  // O PR só é procurado quando a análise terminou e a tarefa foi levada ao agente (ou quando a pessoa pede).
  const {
    delivery,
    searching,
    failed: searchFailed,
    search
  } = useTaskDelivery(client, projectId, { key: taskKey, branch }, analysisFinished && handedOff);
  // Só pergunta quais agentes existem quando a pessoa abre a entrega.
  const agents = usableAgents(useAiToolList(client, handoffOpen));

  return {
    request,
    goal,
    task,
    branch,
    taskKey,
    taskId: cycleTask?.taskId ?? null,
    readiness,
    cycle,
    cycleImplemented,
    analysisFinished,
    agent,
    agents,
    handedOff,
    onHandedOff,
    environment,
    reloadEnvironment,
    harness,
    recheckHarness,
    taskContext,
    delivery,
    searching,
    searchFailed,
    search
  };
}
