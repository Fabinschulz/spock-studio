import type { BootRecord, OpenWorkItem } from '@/shared/schema';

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

/** O que vai para o pedido de engenharia: a tarefa pela chave e pelo título, para o contexto do projeto ser reunido em volta dela. */
export function taskGoal(item: Pick<OpenWorkItem, 'key' | 'title'>): string {
  const title = item.title.trim();
  const clipped = title.length > MAX_TITLE ? `${title.slice(0, MAX_TITLE - 1)}…` : title;
  return `Atuar na tarefa ${item.key}: ${clipped}`;
}
