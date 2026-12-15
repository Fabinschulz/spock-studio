/**
 * O texto que a pessoa escreveu na entrada de pedidos viaja no estado da navegação até a tela que vai tratá-lo: não
 * entra na URL nem fica guardado, e a tela de destino continua sendo quem decide o que fazer com ele.
 */
export interface RequestHandoff {
  requestText: string;
  /** O tipo do item de onde o pedido nasceu (Bug, Story...), quando veio da lista de tarefas; nomeia a branch de trabalho. */
  taskType?: string;
}

export function handoffState(text: string, taskType?: string): RequestHandoff {
  const type = taskType?.trim();
  return { requestText: text.trim(), ...(type ? { taskType: type } : {}) };
}

/** O tipo do item que acompanha o pedido, ou `null` quando o pedido não veio de uma tarefa. */
export function readHandoffTaskType(state: unknown): string | null {
  if (typeof state !== 'object' || state === null || !('taskType' in state)) return null;
  const { taskType } = state;
  return typeof taskType === 'string' && taskType.trim() !== '' ? taskType.trim() : null;
}

/** `null` quando a tela foi aberta sem pedido (pelo menu, por um link) ou o estado não é o esperado. */
export function readHandoff(state: unknown): string | null {
  if (typeof state !== 'object' || state === null || !('requestText' in state)) return null;
  const { requestText } = state;
  return typeof requestText === 'string' && requestText.trim() !== '' ? requestText.trim() : null;
}
