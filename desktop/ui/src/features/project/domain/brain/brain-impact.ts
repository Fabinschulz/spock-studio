import type { BrainIndex } from './brain-graph';
import { CODE_RELATIONS, type BrainNode } from './brain-model';

export interface BrainImpact {
  /** Quem depende do nó. */
  direct: BrainNode[];
  /** Quem depende de quem depende, só entre nós da mesma categoria do nó. */
  second: BrainNode[];
}

function dependentsOf(index: BrainIndex, id: string): BrainNode[] {
  const found = new Map<string, BrainNode>();
  for (const edge of index.incoming.get(id) ?? []) {
    if (!(CODE_RELATIONS as readonly string[]).includes(edge.kind)) continue;
    const node = index.byId.get(edge.source);
    if (node) found.set(node.id, node);
  }
  return [...found.values()];
}

/**
 * Quem seria tocado por uma mudança no nó, só pelo que o mapa enxerga. Um arquivo usado por um módulo tem o módulo como
 * dependente direto, mas o mapa não diz qual arquivo do módulo o usa: seguir dali seria palpite. Por isso o segundo grau só
 * avança por nós da mesma categoria do nó escolhido, onde a relação é a que o detector provou.
 */
export function impactOf(index: BrainIndex, id: string): BrainImpact {
  const origin = index.byId.get(id);
  if (!origin) return { direct: [], second: [] };
  const direct = dependentsOf(index, id);
  const seen = new Set<string>([id, ...direct.map((node) => node.id)]);
  const second: BrainNode[] = [];
  for (const node of direct) {
    if (node.category !== origin.category) continue;
    for (const next of dependentsOf(index, node.id)) {
      if (seen.has(next.id)) continue;
      seen.add(next.id);
      second.push(next);
    }
  }
  return { direct, second };
}
