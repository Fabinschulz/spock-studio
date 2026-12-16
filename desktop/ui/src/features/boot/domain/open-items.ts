import type { BootRecord, ConversationToolUse, OpenWorkItem } from '@/shared/schema';

const OPEN_ITEMS = 'management.open_items';
const TASK_TO_DEVELOPMENT = 'composite.task_to_development';
const MAX_TITLE = 200;

/**
 * O cartão mostra a lista de tarefas quando é a etapa da vez: a consulta das tarefas, ou a composição da tarefa ao
 * desenvolvimento já com o ambiente pronto. Enquanto o motor ainda manda configurar o ambiente (`route` preenchida),
 * escolher tarefa fica para depois: o Spock prepara o terreno primeiro.
 */
export function offersOpenItems(record: BootRecord): boolean {
  const result = record.result;
  if (!result || result.route !== null) return false;
  const id = record.intent?.capabilityId;
  return (
    (id === OPEN_ITEMS && result.outcome === 'answered') || (id === TASK_TO_DEVELOPMENT && result.outcome === 'handoff')
  );
}

/** O valor do filtro `assignee` que pede só as tarefas da pessoa (o mesmo do motor). */
const MINE = 'me';

/** A pessoa pediu "minhas": o quadro abre já filtrado, se a fonte disser quem ela é. */
export function asksForMine(record: BootRecord): boolean {
  return record.steps.some((step) => step.capabilityId === OPEN_ITEMS && (step.filters?.assignee ?? []).includes(MINE));
}

/** O mesmo, para um turno de conversa em que o modelo leu as tarefas pedindo só as da pessoa. */
export function toolsAskForMine(tools: readonly ConversationToolUse[]): boolean {
  return tools.some(
    (tool) =>
      tool.capabilityId === OPEN_ITEMS && tool.status === 'completed' && (tool.filters?.assignee ?? []).includes(MINE)
  );
}

export type TaskGroupId = 'inProgress' | 'todo' | 'other';

export const TASK_GROUP_LABEL: Record<TaskGroupId, string> = {
  inProgress: 'Em andamento',
  todo: 'A fazer',
  other: 'Outras'
};

const TASK_GROUP_ORDER: readonly TaskGroupId[] = ['inProgress', 'todo', 'other'];

export interface TaskGroup {
  id: TaskGroupId;
  label: string;
  items: OpenWorkItem[];
}

/** A categoria vem do provedor como texto: o que não é "em andamento" nem "a fazer" fica em "Outras", sem sumir. */
export function taskGroupOf(item: Pick<OpenWorkItem, 'statusCategory'>): TaskGroupId {
  return item.statusCategory === 'inProgress' || item.statusCategory === 'todo' ? item.statusCategory : 'other';
}

/** Os grupos que têm tarefa, na ordem do trabalho (o que já anda vem antes); dentro de cada um, a ordem original. */
export function groupOpenItems(items: readonly OpenWorkItem[]): TaskGroup[] {
  return TASK_GROUP_ORDER.map((id) => ({
    id,
    label: TASK_GROUP_LABEL[id],
    items: items.filter((item) => taskGroupOf(item) === id)
  })).filter((group) => group.items.length > 0);
}

/** A mesma chave pode existir em duas fontes: a tarefa se identifica pela fonte e pela chave. */
export const taskKeyOf = (item: Pick<OpenWorkItem, 'source' | 'key'>): string => `${item.source}:${item.key}`;

/** A identidade da tarefa na lista de removidas: a mesma chave pode existir em dois projetos. */
export const hiddenTaskId = (projectId: string, item: Pick<OpenWorkItem, 'source' | 'key'>): string =>
  `${projectId}:${taskKeyOf(item)}`;

/** O que vai para o pedido de engenharia: a tarefa pela chave e pelo título, para o contexto do projeto ser reunido em volta dela. */
export function taskGoal(item: Pick<OpenWorkItem, 'key' | 'title'>): string {
  const title = item.title.trim();
  const clipped = title.length > MAX_TITLE ? `${title.slice(0, MAX_TITLE - 1)}…` : title;
  return `Atuar na tarefa ${item.key}: ${clipped}`;
}
