import type { ProjectConversation } from '@/features/conversation-state';
import { followCycle, showCycleOf, type CycleTarget } from '@/features/engineering-cycle';
import { taskGoal } from '@/features/boot';
import type { TaskRequestDraft } from '@/features/engineering-request';
import type { EngineClient } from '@/shared/api';
import { pipelineListResultSchema, type OpenWorkItem } from '@/shared/schema';
import { useValueStore } from '@/shared/utils';
import { useEffect, useRef } from 'react';

import { cycleToReopen, stillExists } from '../domain/resume-cycle';

interface HomeCycleOptions {
  client: EngineClient;
  projectId: string | null;
  engineReady: boolean;
  /** A conversa aberta: o ciclo e o pedido da tarefa pertencem a uma e só aparecem nela. */
  sessionId: string;
  conversation: ProjectConversation;
}

/** Sem ciclo nem pedido guardados, não há mais a que a conversa pertencer. */
function releaseOwnerIfEmpty({ followedCycle, taskRequest, cycleOwner }: ProjectConversation) {
  if (followedCycle.get() === null && taskRequest.get() === null) cycleOwner.set(null);
}

/**
 * Reconfere com o motor o que a Home guardou e, sem acompanhamento nenhum, reabre o ciclo em andamento. Só lê
 * (`pipeline.task.list`): não cria nem altera nada. Roda uma vez por projeto a cada uso do aplicativo.
 */
function useReopenCycle({ client, projectId, engineReady, sessionId, conversation }: HomeCycleOptions) {
  const sessionRef = useRef(sessionId);
  useEffect(() => {
    sessionRef.current = sessionId;
  });

  useEffect(() => {
    if (!engineReady || !projectId || conversation.cycleChecked.get()) return;
    const followedAtStart = conversation.followedCycle.get();
    let cancelled = false;
    client
      .request('pipeline.task.list', { projectId }, pipelineListResultSchema)
      .then(({ tasks }) => {
        if (cancelled) return;
        conversation.cycleChecked.set(true);
        // Quem acompanhou outro plano enquanto o motor respondia não quer o de antes de volta.
        if (conversation.followedCycle.get() !== followedAtStart) return;
        if (followedAtStart) {
          if (!stillExists(followedAtStart, tasks)) {
            conversation.followedCycle.set(null);
            releaseOwnerIfEmpty(conversation);
          }
          return;
        }
        const reopened = cycleToReopen(tasks, conversation.closedCycles.get());
        if (!reopened) return;
        conversation.followedCycle.set(reopened);
        conversation.cycleOwner.set(sessionRef.current);
      })
      .catch(() => {
        // Sem a leitura do motor nada muda: o que estava guardado fica como está e a conferência se repete na próxima abertura.
      });
    return () => {
      cancelled = true;
    };
  }, [client, projectId, engineReady, conversation]);
}

/**
 * O acompanhamento do ciclo e o pedido da tarefa dentro da conversa da Home: guardados por projeto, ligados à conversa em que
 * nasceram e reconferidos com o motor ao abrir a Home.
 */
export function useHomeCycle(options: HomeCycleOptions) {
  const { sessionId, conversation } = options;
  const storedFollowed = useValueStore(conversation.followedCycle);
  const storedRequest = useValueStore(conversation.taskRequest);
  const owner = useValueStore(conversation.cycleOwner);
  // Sem dono (nada ligado a uma conversa) vale em qualquer uma; com dono, só na dele.
  const visible = owner === null || owner === sessionId;
  const followed = visible ? storedFollowed : null;
  const taskRequest = visible ? storedRequest : null;

  useReopenCycle(options);

  const openRequest = (draft: TaskRequestDraft) => {
    conversation.taskRequest.set(draft);
    conversation.cycleOwner.set(sessionId);
  };

  return {
    followed,
    taskRequest,
    /** Há algo do ciclo para mostrar na conversa, com ou sem mensagens nela. */
    present: followed !== null || taskRequest !== null,
    follow: (targets: readonly CycleTarget[], runId?: string) => {
      const next = followCycle(targets, runId);
      conversation.followedCycle.set(next);
      if (next) conversation.cycleOwner.set(sessionId);
      else releaseOwnerIfEmpty(conversation);
    },
    showTask: (key: string) => {
      const current = conversation.followedCycle.get();
      if (current) conversation.followedCycle.set(showCycleOf(current, key));
    },
    closeFollow: () => {
      const current = conversation.followedCycle.get();
      // O que a pessoa fechou de propósito não volta sozinho ao reabrir a Home.
      if (current) {
        const at = Date.now();
        const closed = Object.fromEntries(current.targets.map((target) => [target.key, at]));
        conversation.closedCycles.set({ ...conversation.closedCycles.get(), ...closed });
      }
      conversation.followedCycle.set(null);
      releaseOwnerIfEmpty(conversation);
    },
    /** Escolher uma tarefa prepara o pedido dela aqui mesmo; `bootId` é o Boot que mostrou a lista e leva o pedido até a execução. */
    pickTask: (item: OpenWorkItem, bootId?: string) => {
      openRequest({ goal: taskGoal(item), taskType: item.type, ...(bootId ? { bootId } : {}) });
    },
    closeRequest: () => {
      conversation.taskRequest.set(null);
      releaseOwnerIfEmpty(conversation);
    }
  };
}

export type HomeCycle = ReturnType<typeof useHomeCycle>;
