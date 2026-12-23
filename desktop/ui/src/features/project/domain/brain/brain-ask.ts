import { linksOf, type BrainIndex } from './brain-graph';
import type { BrainNode } from './brain-model';

/** A região sobre a qual a pessoa vai perguntar, como o motor a entende. O texto é dele: a tela só diz de onde. */
export interface AskRegion {
  kind: 'file' | 'module' | 'knowledge';
  target: string;
}

const idOf = (node: BrainNode) => node.id.slice(node.id.indexOf(':') + 1);

/**
 * Devolve nulo para o que não tem região (projeto, decisão, biblioteca, fonte externa, Harness e conhecimento sem âncora no mapa): sem arquivo,
 * o motor não teria o que dizer.
 */
export function askRegion(index: BrainIndex, node: BrainNode): AskRegion | null {
  if (node.category === 'file') return node.detail ? { kind: 'file', target: node.detail } : null;
  if (node.category === 'module') return { kind: 'module', target: idOf(node) };
  if (node.category !== 'knowledge') return null;
  const anchored = linksOf(index, node.id).out.some(({ edge }) => edge.kind === 'anchors');
  return anchored ? { kind: 'knowledge', target: idOf(node) } : null;
}
