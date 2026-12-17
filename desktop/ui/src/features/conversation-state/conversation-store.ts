import { CLOSED_TASK_VIEW, createBootSession, type BootSession, type TaskViewMemory } from '@/features/boot';
import type { FollowedCycle } from '@/features/engineering-cycle';
import type { TaskRequestDraft } from '@/features/engineering-request';
import { createValueStore, type ValueStore } from '@/shared/utils';

import { loadAwaiting, saveAwaiting, type AwaitingRequest } from './awaiting';

/** Tudo o que a conversa de um projeto precisa lembrar quando a pessoa sai da Home e volta. */
export interface ProjectConversation {
  /** O pedido em andamento ou o último resultado. */
  boot: BootSession;
  /** O pedido que parou por falta de uma conexão e que o Spock retoma quando ela existir. */
  awaiting: ValueStore<AwaitingRequest | null>;
  /** As tarefas marcadas na lista, por fonte e chave. */
  selection: ValueStore<ReadonlySet<string>>;
  /** O plano aberto e a tarefa em prévia na lista de tarefas. */
  taskView: ValueStore<TaskViewMemory>;
  /** As tarefas do plano aprovado que a pessoa acompanha na conversa. */
  followedCycle: ValueStore<FollowedCycle | null>;
  /** A tarefa escolhida na lista cujo pedido de engenharia está sendo preparado na conversa. */
  taskRequest: ValueStore<TaskRequestDraft | null>;
  /** O que a pessoa já escreveu no campo e ainda não enviou. */
  draft: ValueStore<string>;
}

export interface ConversationStore {
  forProject: (projectId: string | null) => ProjectConversation;
}

const NO_PROJECT = '';

function createProjectConversation(projectId: string): ProjectConversation {
  const awaiting = createValueStore<AwaitingRequest | null>(projectId === NO_PROJECT ? null : loadAwaiting(projectId));
  const persisted: ValueStore<AwaitingRequest | null> = {
    ...awaiting,
    set: (next) => {
      awaiting.set(next);
      if (projectId !== NO_PROJECT) saveAwaiting(projectId, next);
    }
  };
  return {
    boot: createBootSession(),
    awaiting: persisted,
    selection: createValueStore<ReadonlySet<string>>(new Set()),
    taskView: createValueStore<TaskViewMemory>(CLOSED_TASK_VIEW),
    followedCycle: createValueStore<FollowedCycle | null>(null),
    taskRequest: createValueStore<TaskRequestDraft | null>(null),
    draft: createValueStore('')
  };
}

/** Uma conversa por projeto, criada na primeira vez que a Home a pede e guardada até o aplicativo fechar. */
export function createConversationStore(): ConversationStore {
  const projects = new Map<string, ProjectConversation>();
  return {
    forProject: (projectId) => {
      const key = projectId ?? NO_PROJECT;
      let conversation = projects.get(key);
      if (!conversation) {
        conversation = createProjectConversation(key);
        projects.set(key, conversation);
      }
      return conversation;
    }
  };
}
