import type { BrainIndex } from './brain-graph';
import type { BrainCategory, BrainEdge, BrainGraph, BrainNode } from './brain-model';

/** Os tetos da cena, de `docs/project-brain/BRAIN_3D.md` §7.4. Ficam aqui, nomeados, para a validação medir e corrigir num lugar só. */
export const SCENE_LIMITS = { nodes: 1500, edges: 6000 } as const;

/** Quantos saltos a profundidade conta antes de achatar o resto: longe demais já não distingue nada. */
const MAX_DEPTH = 6;

/**
 * A profundidade (Z) de cada nó é a distância em saltos de relação até o nó selecionado, pelas arestas que o grafo tem. Sem
 * seleção não há profundidade: a cena é um disco. O que a seleção não alcança fica no fundo, no último nível.
 */
export function sceneDepths(index: BrainIndex, selectedId: string | null): ReadonlyMap<string, number> | null {
  if (selectedId === null || !index.byId.has(selectedId)) return null;
  const depth = new Map<string, number>([[selectedId, 0]]);
  let frontier = [selectedId];
  for (let hop = 1; hop <= MAX_DEPTH && frontier.length > 0; hop += 1) {
    const next: string[] = [];
    for (const id of frontier) {
      for (const edge of [...(index.outgoing.get(id) ?? []), ...(index.incoming.get(id) ?? [])]) {
        const other = edge.source === id ? edge.target : edge.source;
        if (!depth.has(other)) {
          depth.set(other, hop);
          next.push(other);
        }
      }
    }
    frontier = next;
  }
  for (const id of index.byId.keys()) if (!depth.has(id)) depth.set(id, MAX_DEPTH + 1);
  return depth;
}

/** O grafo passa do que a cena desenha bem: quem chama recolhe o módulo aberto há mais tempo. */
export const overCeiling = (nodes: number, edges: number) => nodes > SCENE_LIMITS.nodes || edges > SCENE_LIMITS.edges;

/**
 * A forma de um nó diz o que ele é, para a categoria não depender de cor: o que vem do código é redondo, o que uma pessoa
 * aprovou é losango, o que uma pessoa decidiu é quadrado, o que vem de fora é hexágono, o que o Spock aplicou ao projeto é triângulo.
 */
export type NodeShape = 'circle' | 'diamond' | 'square' | 'hexagon' | 'triangle';

export const NODE_SHAPE: Record<BrainCategory, NodeShape> = {
  project: 'circle',
  module: 'circle',
  file: 'circle',
  knowledge: 'diamond',
  shared: 'diamond',
  decision: 'square',
  harness: 'triangle',
  external: 'hexagon'
};

/** Quantos nós há de cada categoria no grafo inteiro, sem olhar filtro: a legenda diz o que voltaria ao mostrar a categoria. */
export function categoryCounts(graph: BrainGraph): Map<BrainCategory, number> {
  const counts = new Map<BrainCategory, number>();
  for (const node of graph.nodes) counts.set(node.category, (counts.get(node.category) ?? 0) + 1);
  return counts;
}

/**
 * Mostra ou esconde uma categoria. Conjunto vazio quer dizer "todas", então esconder a primeira vira "todas menos esta", e voltar a
 * mostrar a última devolve o conjunto vazio. Esconder a única que sobrou não faz nada: a cena não fica sem nenhuma categoria.
 */
const MODULE_PREFIX = 'module:';

/**
 * O módulo que um duplo clique no desenho deve abrir: o id do módulo, ou nulo quando não há o que abrir (não é módulo, já está
 * aberto ou não tem arquivo no índice). Fechar fica de fora de propósito: um duplo clique sem querer não desmonta o que se lia.
 */
export function moduleToOpen(index: BrainIndex, nodeId: string): string | null {
  const node = index.byId.get(nodeId);
  if (node?.category !== 'module' || !node.module || node.module.loaded || node.module.members === 0) return null;
  return nodeId.slice(MODULE_PREFIX.length);
}

export function toggleCategory(
  selected: ReadonlySet<BrainCategory>,
  category: BrainCategory,
  available: readonly BrainCategory[]
): Set<BrainCategory> {
  const shown = new Set(selected.size === 0 ? available : selected);
  if (shown.has(category)) {
    if (shown.size === 1) return new Set(selected);
    shown.delete(category);
  } else {
    shown.add(category);
  }
  return available.every((item) => shown.has(item)) ? new Set() : shown;
}

/** O que a cor de um nó diz: o estado que o Spock conhece dele. A categoria não tem cor; o tamanho vem do grau. */
export type NodeTone = 'selected' | 'danger' | 'warning' | 'info' | 'neutral';

export const NODE_TONES: readonly NodeTone[] = ['selected', 'danger', 'warning', 'info', 'neutral'];

export function nodeTone(node: BrainNode, selected: boolean): NodeTone {
  if (selected) return 'selected';
  if (node.evidence && node.evidence.violations > 0) return 'danger';
  if (node.outdated) return 'warning';
  if (node.category === 'external') return 'info';
  return 'neutral';
}

/**
 * A marca que acompanha o estado além da cor (WCAG 1.4.1), no desenho e na legenda: violação é um disco com exclamação, desatualizado
 * é um relógio. Selecionado, fonte externa (hexágono) e sem alerta já se distinguem pelo anel e pela forma.
 */
export type NodeMark = 'alert' | 'clock';

/** A marca do estado do nó, mesmo quando ele está escolhido (a seleção troca a cor, não o que o Spock sabe dele). */
export function nodeMark(node: BrainNode): NodeMark | null {
  const tone = nodeTone(node, false);
  return tone === 'danger' ? 'alert' : tone === 'warning' ? 'clock' : null;
}

/** O traço de uma ligação diz como o Spock sabe dela: pasta (fino), detectada (cheio), declarada (tracejado) ou rompida (pontilhado). */
export type LineStyle = 'structure' | 'detected' | 'declared' | 'broken';

export const LINE_STYLES: readonly LineStyle[] = ['structure', 'detected', 'declared', 'broken'];

export function lineStyle(edge: BrainEdge): LineStyle {
  if (edge.kind === 'contains') return 'structure';
  return edge.proof === 'declared' ? 'declared' : edge.proof === 'broken' ? 'broken' : 'detected';
}

export interface LegendCounts {
  tones: Record<NodeTone, number>;
  lines: Record<LineStyle, number>;
  nodes: number;
  edges: number;
}

/** O que a legenda conta: só o que passa pela busca e pelos filtros, o mesmo que o desenho mostra. */
export function legendCounts(graph: BrainGraph, visible: ReadonlySet<string>, selectedId: string | null): LegendCounts {
  const tones: Record<NodeTone, number> = { selected: 0, danger: 0, warning: 0, info: 0, neutral: 0 };
  const lines: Record<LineStyle, number> = { structure: 0, detected: 0, declared: 0, broken: 0 };
  let nodes = 0;
  let edges = 0;
  for (const node of graph.nodes) {
    if (!visible.has(node.id)) continue;
    nodes += 1;
    tones[nodeTone(node, node.id === selectedId)] += 1;
  }
  for (const edge of graph.edges) {
    if (!visible.has(edge.source) || !visible.has(edge.target)) continue;
    edges += 1;
    lines[lineStyle(edge)] += 1;
  }
  return { tones, lines, nodes, edges };
}

/** Quantos nós têm violação e quantos estão desatualizados no grafo inteiro, para o resumo em texto de quem não vê o desenho. */
export function alertCounts(graph: BrainGraph): { violations: number; outdated: number } {
  let violations = 0;
  let outdated = 0;
  for (const node of graph.nodes) {
    const tone = nodeTone(node, false);
    if (tone === 'danger') violations += 1;
    else if (tone === 'warning') outdated += 1;
  }
  return { violations, outdated };
}
