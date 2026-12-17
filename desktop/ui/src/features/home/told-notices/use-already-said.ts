import { toldLinesOf } from '@/features/boot';
import { repeatedLines, type ProjectConversation } from '@/features/conversation-state';
import type { BootRecord } from '@/shared/schema';
import { useEffect, useMemo, useRef } from 'react';

/**
 * O que um pedido anterior desta conversa já mostrou do resultado `record`, para o cartão recolher em vez de repetir. Registra o
 * que este resultado diz depois de ele aparecer, então o próprio resultado nunca se esconde de si mesmo. Quando o ambiente muda
 * (`environment`: modelo, preparo, serviços), a conversa esquece o que disse: o aviso pode voltar, porque agora é outra situação.
 */
export function useAlreadySaid(
  conversation: ProjectConversation,
  sessionId: string,
  record: BootRecord | null,
  environment: string
): ReadonlySet<string> {
  const lines = useMemo(() => (record?.result ? toldLinesOf(record.result) : []), [record]);
  const bootId = record?.id ?? null;

  // Enquanto o motor ainda não respondeu o que há no ambiente (`?`), nada vale como mudança.
  const known = useRef(environment);
  useEffect(() => {
    if (environment.includes('?') || environment === known.current) return;
    // O que se sabia pela metade e agora se sabe inteiro não é mudança; só vale a troca entre dois estados conhecidos.
    const changed = !known.current.includes('?');
    known.current = environment;
    if (changed) conversation.told.forgetAll();
  }, [conversation, environment]);

  useEffect(() => {
    if (bootId) conversation.told.tell(sessionId, lines, bootId);
  }, [conversation, sessionId, bootId, lines]);

  return bootId ? repeatedLines(conversation.told, sessionId, bootId, lines) : NOTHING;
}

const NOTHING: ReadonlySet<string> = new Set();

/** O que do ambiente muda o que os avisos dizem. `?` quando o motor ainda não respondeu. */
export function environmentSignature(facts: {
  model: boolean | null;
  prepare: boolean | null;
  connections: boolean | null;
  agent: boolean | null;
}): string {
  const part = (value: boolean | null) => (value === null ? '?' : String(value));
  return [facts.model, facts.prepare, facts.connections, facts.agent].map(part).join('|');
}
