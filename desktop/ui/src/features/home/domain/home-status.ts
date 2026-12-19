import type { HomeWorkspaceFacts } from '../components/home-header/home-header';

export type HomeStatusTone = 'ok' | 'warn' | 'muted';

/**
 * Um rótulo só para a pergunta "está tudo pronto?". Só diz "conectado" com o que o motor confirmou; enquanto algo ainda
 * está sendo conferido, diz isso, em vez de supor.
 */
export function homeStatusOf(
  facts: HomeWorkspaceFacts,
  projectOpen: boolean,
  connectionsAttention: number
): { label: string; tone: HomeStatusTone } {
  if (!projectOpen) return { label: 'Sem projeto', tone: 'muted' };
  const modelKnown = facts.model !== null || facts.agent !== null;
  if (facts.harness === null || !modelKnown || facts.connections === null) {
    return { label: 'Conferindo', tone: 'muted' };
  }
  const ready = facts.harness && Boolean(facts.model || facts.agent) && facts.connections && connectionsAttention === 0;
  return ready ? { label: 'Projeto conectado', tone: 'ok' } : { label: 'Falta configurar', tone: 'warn' };
}
