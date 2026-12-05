import type { BrainGraph, BrainNode } from './brain-model';
import { CATEGORY_LABEL } from './brain-text';

const fold = (text: string) =>
  text
    .normalize('NFD')
    .replace(/\p{Diacritic}/gu, '')
    .toLowerCase();

/**
 * Busca local por nome, caminho e categoria, sem acento nem caixa. Todas as palavras precisam aparecer. Quem tem a palavra no
 * nome vem antes de quem a tem só no caminho ou na categoria. O conteúdo dos arquivos não entra: ele só o índice conhece.
 */
export function searchBrain(graph: BrainGraph, query: string): BrainNode[] {
  const words = fold(query).split(/\s+/).filter(Boolean);
  if (words.length === 0) return [];
  const ranked: { node: BrainNode; rank: number }[] = [];
  for (const node of graph.nodes) {
    const label = fold(node.label);
    const rest = fold(`${node.detail ?? ''} ${CATEGORY_LABEL[node.category]}`);
    if (!words.every((word) => label.includes(word) || rest.includes(word))) continue;
    const startsWith = words.every((word) => label.startsWith(word)) ? 0 : 1;
    const inLabel = words.every((word) => label.includes(word)) ? 0 : 2;
    ranked.push({ node, rank: startsWith + inLabel });
  }
  return ranked
    .sort((a, b) => a.rank - b.rank || a.node.label.localeCompare(b.node.label, 'pt-BR'))
    .map((item) => item.node);
}
