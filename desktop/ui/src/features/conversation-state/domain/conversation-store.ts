import { CLOSED_TASK_VIEW, createBootSession, type BootSession, type TaskViewMemory } from '@/features/boot';
import type { FollowedCycle } from '@/features/engineering-cycle';
import type { TaskRequestDraft } from '@/features/engineering-request';
import { createValueStore, type ValueStore } from '@/shared/utils';

import { loadAwaiting, saveAwaiting, type AwaitingRequest } from './awaiting';
import {
  closedCyclesSlot,
  cycleOwnerSlot,
  draftSlot,
  followedCycleSlot,
  taskRequestSlot,
  type ClosedCycles
} from './conversation-slots';
import { loadSlot, saveSlot, type SlotSpec } from './stored-slot';
import { createToldNotices, type ToldNotices } from './told-notices';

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
  /** As tarefas do plano aprovado que a pessoa acompanha na conversa. Guardado: volta depois de fechar o aplicativo. */
  followedCycle: ValueStore<FollowedCycle | null>;
  /** A tarefa escolhida na lista cujo pedido de engenharia está sendo preparado na conversa. Guardado, com validade curta. */
  taskRequest: ValueStore<TaskRequestDraft | null>;
  /** A conversa (sessão) a que o ciclo e o pedido da tarefa pertencem; `null` quando não foram ligados a nenhuma. */
  cycleOwner: ValueStore<string | null>;
  /** Quando a pessoa fechou o acompanhamento de cada tarefa, para a Home não o reabrir sozinha. */
  closedCycles: ValueStore<ClosedCycles>;
  /** A Home já conferiu, neste uso do aplicativo, se há ciclo em andamento para reabrir. */
  cycleChecked: ValueStore<boolean>;
  /** O que a pessoa já escreveu no campo e ainda não enviou. Guardado, com validade curta. */
  draft: ValueStore<string>;
  /** O que o Spock já disse em cada conversa deste projeto, para não repetir o mesmo aviso a cada pedido. */
  told: ToldNotices;
}

export interface ConversationStore {
  forProject: (projectId: string | null) => ProjectConversation;
}

const NO_PROJECT = '';

/** Um valor em memória que também vai para o armazenamento local; sem projeto ele vale só em memória. */
function storedStore<T>(projectId: string, spec: SlotSpec<T>): ValueStore<T | null> {
  const stored = projectId === NO_PROJECT ? null : loadSlot(spec, projectId);
  const store = createValueStore<T | null>(stored);
  return {
    ...store,
    set: (next) => {
      store.set(next);
      if (projectId !== NO_PROJECT) saveSlot(spec, projectId, next);
    }
  };
}

function storedDraft(projectId: string): ValueStore<string> {
  const store = storedStore(projectId, draftSlot);
  return {
    get: () => store.get() ?? '',
    // Campo vazio não guarda nada: a próxima abertura começa limpa.
    set: (next) => store.set(next.trim() === '' ? null : next),
    subscribe: store.subscribe
  };
}

function storedClosed(projectId: string): ValueStore<ClosedCycles> {
  const store = storedStore(projectId, closedCyclesSlot);
  return {
    get: () => store.get() ?? {},
    set: (next) => store.set(Object.keys(next).length === 0 ? null : next),
    subscribe: store.subscribe
  };
}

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
    followedCycle: storedStore(projectId, followedCycleSlot),
    taskRequest: storedStore(projectId, taskRequestSlot),
    cycleOwner: storedStore(projectId, cycleOwnerSlot),
    closedCycles: storedClosed(projectId),
    cycleChecked: createValueStore(false),
    draft: storedDraft(projectId),
    told: createToldNotices()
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
