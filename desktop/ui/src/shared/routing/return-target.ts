import { handoffState, type RequestHandoff } from './handoff';
import { paths, type RouteName } from './paths';

/**
 * De onde a pessoa veio quando uma tela a manda configurar algo em outra: a tela de destino mostra o caminho de volta e
 * quem chega por outro caminho (menu, link) não tem nada disso. Viaja no estado da navegação, como o `RequestHandoff`.
 */
export interface ReturnTarget {
  to: RouteName;
  /** Completa "Voltar para …" no botão: "o pedido de engenharia". */
  label: string;
  /**
   * O endereço exato da tela de origem, quando ela tem um (a execução `/execucao/run-1`). Sem ele volta-se para a tela
   * de `to`. Só vale um caminho interno do aplicativo.
   */
  path?: string;
  /** O que a pessoa já tinha escrito na tela de origem: volta junto, para a configuração não custar o texto. */
  requestText?: string;
}

export function returnState(target: ReturnTarget): { returnTo: ReturnTarget } {
  return { returnTo: target };
}

/** Um caminho dentro do aplicativo: começa com uma barra só e não carrega endereço de outro lugar. */
function isInternalPath(value: unknown): value is string {
  return typeof value === 'string' && /^\/(?!\/)[^\s\\]*$/.test(value);
}

/** `null` sem origem ou com um estado que não é o esperado: a tela de destino então não mostra o atalho. */
export function readReturnTarget(state: unknown): ReturnTarget | null {
  if (typeof state !== 'object' || state === null || !('returnTo' in state)) return null;
  const { returnTo } = state;
  if (typeof returnTo !== 'object' || returnTo === null) return null;
  const { to, label } = returnTo as Record<string, unknown>;
  if (typeof to !== 'string' || !Object.hasOwn(paths, to)) return null;
  if (typeof label !== 'string' || label.trim() === '') return null;
  const { requestText, path } = returnTo as { requestText?: unknown; path?: unknown };
  return {
    to: to as RouteName,
    label: label.trim(),
    ...(isInternalPath(path) ? { path } : {}),
    ...(typeof requestText === 'string' && requestText.trim() !== '' ? { requestText: requestText.trim() } : {})
  };
}

/** O destino e o estado com que voltar: o texto escrito antes entra como a entrada de pedidos o entregaria. */
export function returnDestination(target: ReturnTarget): { path: string; state?: RequestHandoff } {
  return {
    path: target.path ?? paths[target.to],
    ...(target.requestText ? { state: handoffState(target.requestText) } : {})
  };
}
