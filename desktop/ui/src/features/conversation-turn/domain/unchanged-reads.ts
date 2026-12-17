import type { ConversationToolUse } from '@/shared/schema';

/**
 * Leituras do estado do projeto (serviços conectados, ambiente preparado). O modelo costuma relê-las a cada turno e o motor devolve
 * a mesma manchete enquanto nada muda; repeti-la em cada resposta faz parecer que a conversa é sobre isso.
 */
const STATUS_READS: ReadonlySet<string> = new Set(['connections.list', 'engineering.harness_status']);

/**
 * Quais leituras deste turno (pela posição) repetem, palavra por palavra, a última vez que a conversa leu a mesma coisa. Só as de
 * estado: o que o modelo buscou ou listou para responder a esta pergunta fica sempre à vista.
 */
export function unchangedReads(
  earlier: readonly (readonly ConversationToolUse[])[],
  tools: readonly ConversationToolUse[]
): ReadonlySet<number> {
  const lastHeadline = new Map<string, string>();
  for (const list of earlier)
    for (const tool of list)
      if (tool.status === 'completed' && STATUS_READS.has(tool.capabilityId) && tool.headline)
        lastHeadline.set(tool.capabilityId, tool.headline);
  const unchanged = new Set<number>();
  tools.forEach((tool, index) => {
    if (tool.status === 'completed' && tool.headline && lastHeadline.get(tool.capabilityId) === tool.headline)
      unchanged.add(index);
  });
  return unchanged;
}
