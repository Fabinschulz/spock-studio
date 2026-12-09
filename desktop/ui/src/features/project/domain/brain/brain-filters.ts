import { ancestorsOf, type BrainIndex } from './brain-graph';
import { nodeIds, type BrainCategory, type BrainEdge, type BrainNode, type BrainRelation } from './brain-model';

/** Conjunto vazio quer dizer "todos": quem não escolheu nada não esconde nada. */
export interface BrainFilters {
  categories: ReadonlySet<BrainCategory>;
  /** Um módulo: mostra ele, os arquivos dele e o conhecimento ancorado neles. */
  module: string | null;
  relations: ReadonlySet<BrainRelation>;
  onlyOutdated: boolean;
  onlyGaps: boolean;
  /** Saltos de relação a partir do nó selecionado. Sem seleção, não filtra. */
  maxDepth: number | null;
}

export const NO_FILTERS: BrainFilters = {
  categories: new Set(),
  module: null,
  relations: new Set(),
  onlyOutdated: false,
  onlyGaps: false,
  maxDepth: null
};

export const isFiltering = (filters: BrainFilters) =>
  filters.categories.size > 0 ||
  filters.module !== null ||
  filters.relations.size > 0 ||
  filters.onlyOutdated ||
  filters.onlyGaps ||
  filters.maxDepth !== null;

/**
 * Recortes do mapa (presets). Cada um é só uma combinação dos filtros que já existem, então não muda o grafo nem inventa
 * relação: escolher um recorte e mexer nos filtros à mão são a mesma coisa. A visualização (mapa/lista/tabela/evolução) é
 * outra escolha, à parte.
 */
export type BrainViewMode = 'overview' | 'modules' | 'dependencies' | 'files' | 'full';

export const VIEW_MODES: readonly { id: BrainViewMode; label: string; hint: string }[] = [
  { id: 'overview', label: 'Visão geral', hint: 'Módulos e o que o projeto registrou, sem os arquivos.' },
  { id: 'modules', label: 'Módulos', hint: 'Só os módulos e as relações entre eles.' },
  { id: 'dependencies', label: 'Dependências', hint: 'Módulos e arquivos ligados por importação, uso ou teste.' },
  { id: 'files', label: 'Arquivos', hint: 'Só os arquivos dos módulos abertos.' },
  { id: 'full', label: 'Rede completa', hint: 'Tudo o que o mapa tem, sem esconder nada.' }
];

const PRESET_CATEGORIES: Record<BrainViewMode, readonly BrainCategory[]> = {
  overview: ['module', 'knowledge', 'shared', 'decision', 'harness', 'external'],
  modules: ['module'],
  dependencies: ['module', 'file'],
  files: ['file'],
  full: []
};

const PRESET_RELATIONS: Record<BrainViewMode, readonly BrainRelation[]> = {
  overview: [],
  modules: [],
  dependencies: ['imports', 'uses', 'tests'],
  files: [],
  full: []
};

/** Aplica o modo sobre os filtros atuais: troca só categorias e relações, e deixa módulo, estado e profundidade como estavam. */
export function applyViewMode(filters: BrainFilters, mode: BrainViewMode): BrainFilters {
  return {
    ...filters,
    categories: new Set(PRESET_CATEGORIES[mode]),
    relations: new Set(PRESET_RELATIONS[mode])
  };
}

const sameSet = <T>(a: ReadonlySet<T>, b: readonly T[]) => a.size === b.length && b.every((item) => a.has(item));

/** O modo que as categorias e relações atuais formam, ou nulo quando a pessoa montou outra combinação à mão. */
export function currentViewMode(filters: BrainFilters): BrainViewMode | null {
  return (
    VIEW_MODES.find(
      ({ id }) => sameSet(filters.categories, PRESET_CATEGORIES[id]) && sameSet(filters.relations, PRESET_RELATIONS[id])
    )?.id ?? null
  );
}

export interface FilterResult {
  /** Os nós que passam em todos os filtros: é o que o contador conta. */
  matching: ReadonlySet<string>;
  /** Os que passam, mais os de cima deles, para a árvore não perder o caminho. */
  visible: ReadonlySet<string>;
  total: number;
}

const edgeAllowed = (edge: BrainEdge, relations: ReadonlySet<BrainRelation>) =>
  relations.size === 0 ? edge.kind !== 'contains' : relations.has(edge.kind);

/** Distância em saltos, pelas relações que o filtro deixa valer, a partir de um nó. */
function distancesFrom(index: BrainIndex, start: string, relations: ReadonlySet<BrainRelation>, limit: number) {
  const distance = new Map<string, number>([[start, 0]]);
  let frontier = [start];
  for (let hop = 1; hop <= limit && frontier.length > 0; hop += 1) {
    const next: string[] = [];
    for (const id of frontier) {
      const edges = [...(index.outgoing.get(id) ?? []), ...(index.incoming.get(id) ?? [])];
      for (const edge of edges) {
        if (!edgeAllowed(edge, relations)) continue;
        const other = edge.source === id ? edge.target : edge.source;
        if (!distance.has(other)) {
          distance.set(other, hop);
          next.push(other);
        }
      }
    }
    frontier = next;
  }
  return distance;
}

/** Os nós do módulo: ele, os arquivos dele, o conhecimento ancorado em qualquer um dos dois e o Harness que os gerencia. */
function moduleScope(index: BrainIndex, module: string): Set<string> {
  const scope = new Set<string>([nodeIds.module(module)]);
  for (const file of index.children.get(nodeIds.module(module)) ?? []) scope.add(file.id);
  for (const id of [...scope]) {
    for (const edge of index.incoming.get(id) ?? []) {
      if (edge.kind === 'anchors' || edge.kind === 'manages') scope.add(edge.source);
    }
  }
  return scope;
}

/**
 * Filtrar esconde e esmaece; nunca altera o grafo. `hits` são os ids que a busca achou (nulo: sem busca) e valem como mais um
 * filtro, para o contador dizer quantos nós passam em tudo.
 */
export function applyFilters(
  index: BrainIndex,
  filters: BrainFilters,
  selectedId: string | null,
  hits: ReadonlySet<string> | null = null
): FilterResult {
  const { nodes } = index.graph;
  if (!isFiltering(filters) && hits === null) {
    const all = new Set(nodes.map((node) => node.id));
    return { matching: all, visible: all, total: nodes.length };
  }
  const scope = filters.module === null ? null : moduleScope(index, filters.module);
  const reach =
    filters.maxDepth !== null && selectedId !== null && index.byId.has(selectedId)
      ? distancesFrom(index, selectedId, filters.relations, filters.maxDepth)
      : null;

  const passes = (node: BrainNode) =>
    (filters.categories.size === 0 || filters.categories.has(node.category)) &&
    (scope === null || scope.has(node.id)) &&
    (reach === null || reach.has(node.id)) &&
    (hits === null || hits.has(node.id)) &&
    (!filters.onlyOutdated || node.outdated) &&
    (!filters.onlyGaps || node.gaps.length > 0);

  const matching = new Set(nodes.filter(passes).map((node) => node.id));
  const visible = new Set(matching);
  for (const id of matching) for (const ancestor of ancestorsOf(index, id)) visible.add(ancestor.id);
  return { matching, visible, total: nodes.length };
}
