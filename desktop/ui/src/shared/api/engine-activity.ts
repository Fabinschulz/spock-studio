/**
 * Quantas perguntas ao motor estão sem resposta. A interface usa o número para dizer que há trabalho em andamento sem
 * que cada tela precise avisar: uma geração por modelo demora segundos, e a pessoa precisa ver que algo acontece.
 */
let pending = 0;
const listeners = new Set<() => void>();

const notify = () => listeners.forEach((listener) => listener());

/** Marca o começo de uma pergunta; devolve o que a encerra. */
export function beginEngineRequest(): () => void {
  pending += 1;
  notify();
  let ended = false;
  return () => {
    if (ended) return;
    ended = true;
    pending -= 1;
    notify();
  };
}

export function subscribeEngineActivity(listener: () => void): () => void {
  listeners.add(listener);
  return () => void listeners.delete(listener);
}

export const engineRequestsPending = () => pending;
