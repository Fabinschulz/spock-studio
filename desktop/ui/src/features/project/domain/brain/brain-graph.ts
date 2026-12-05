import type { BrainEdge, BrainGraph, BrainNode } from './brain-model';

/** O grafo com os acessos que quem o lê precisa: nó por id, arestas de saída e de entrada, filhos. */
export interface BrainIndex {
  graph: BrainGraph;
  byId: ReadonlyMap<string, BrainNode>;
  outgoing: ReadonlyMap<string, readonly BrainEdge[]>;
  incoming: ReadonlyMap<string, readonly BrainEdge[]>;
  children: ReadonlyMap<string, readonly BrainNode[]>;
}

const push = <T>(map: Map<string, T[]>, key: string, value: T) => {
  const list = map.get(key);
  if (list) list.push(value);
  else map.set(key, [value]);
};

export function indexGraph(graph: BrainGraph): BrainIndex {
  const outgoing = new Map<string, BrainEdge[]>();
  const incoming = new Map<string, BrainEdge[]>();
  const children = new Map<string, BrainNode[]>();
  for (const edge of graph.edges) {
    push(outgoing, edge.source, edge);
    push(incoming, edge.target, edge);
  }
  for (const node of graph.nodes) {
    if (node.parentId !== null) push(children, node.parentId, node);
  }
  return { graph, byId: new Map(graph.nodes.map((node) => [node.id, node])), outgoing, incoming, children };
}

export interface BrainLink {
  edge: BrainEdge;
  /** O nó do outro lado da aresta. */
  node: BrainNode;
}

/** As arestas de um nó, sem a estrutura de pastas: o que o item depende (`out`) e quem depende dele (`in`). */
export function linksOf(index: BrainIndex, id: string): { out: BrainLink[]; in: BrainLink[] } {
  const pair = (edges: readonly BrainEdge[] | undefined, side: 'source' | 'target'): BrainLink[] =>
    (edges ?? [])
      .filter((edge) => edge.kind !== 'contains')
      .flatMap((edge) => {
        const node = index.byId.get(edge[side]);
        return node ? [{ edge, node }] : [];
      });
  return { out: pair(index.outgoing.get(id), 'target'), in: pair(index.incoming.get(id), 'source') };
}

/** Do nó até o projeto, de cima para baixo, sem o próprio nó. */
export function ancestorsOf(index: BrainIndex, id: string): BrainNode[] {
  const chain: BrainNode[] = [];
  let current = index.byId.get(id)?.parentId ?? null;
  while (current !== null) {
    const node = index.byId.get(current);
    if (!node) break;
    chain.unshift(node);
    current = node.parentId;
  }
  return chain;
}
