import { forceCollide, forceLink, forceManyBody, forceSimulation, forceX, forceY, forceZ } from 'd3-force-3d';

import { PROJECT_NODE_ID, type BrainCategory, type BrainGraph, type BrainNode } from './brain-model';

/** Os números do layout, nomeados para a validação (B3D-5) medir e corrigir num lugar só. */
export const LAYOUT = {
  /** Converge em no máximo isto e congela: não há simulação contínua. */
  maxIterations: 300,
  /** Raio da casca dos módulos e dos demais domínios, em unidades da cena. */
  moduleRing: 120,
  domainRing: 175,
  fileRing: 26,
  /** A força com que a relação de código aproxima dois nós; a de estrutura é mais forte. */
  relationStrength: 0.04,
  structureStrength: 0.6,
  /** A atração fraca ao centro: segura o que quase não tem relação sem desfazer os agrupamentos. */
  centering: 0.02
} as const;

export type Position = readonly [x: number, y: number, z: number];

export interface LayoutRun {
  /** Avança até `iterations` passos e diz se terminou. Pensado para fatias de quadro. */
  tick(iterations: number): boolean;
  positions(): ReadonlyMap<string, Position>;
  readonly done: boolean;
  readonly iterations: number;
}

interface SimNode {
  id: string;
  x: number;
  y: number;
  z: number;
  fx?: number | null;
  fy?: number | null;
  fz?: number | null;
  radius: number;
}

interface SimLink {
  source: string;
  target: string;
  strength: number;
  distance: number;
}

/** O mesmo grafo dá as mesmas posições: o sorteio é semeado e as posições iniciais saem do id, não de `Math.random`. */
function mulberry32(seed: number) {
  let state = seed >>> 0;
  return () => {
    state = (state + 0x6d2b79f5) >>> 0;
    let t = state;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function hash(text: string): number {
  let h = 2166136261;
  for (let i = 0; i < text.length; i += 1) {
    h ^= text.charCodeAt(i);
    h = Math.imul(h, 16777619);
  }
  return h >>> 0;
}

/** Uma direção qualquer da esfera, tirada do id: o mesmo nó nasce sempre do mesmo lado. */
function direction(id: string): [number, number, number] {
  const up = (hash(id) % 10000) / 5000 - 1;
  const turn = ((hash(`${id}#giro`) % 10000) / 10000) * Math.PI * 2;
  const flat = Math.sqrt(1 - up * up);
  return [flat * Math.cos(turn), flat * Math.sin(turn), up];
}

/** O que o grau soma ao tamanho nunca passa disto: um módulo com centenas de relações não pode cobrir os vizinhos. */
const MAX_DEGREE_SIZE = 8;

/** Tamanho pelo grau real do nó (em escala log, com teto): quantas relações ele tem, não uma "importância" inventada. */
export function nodeSize(node: BrainNode, relations: number): number {
  const weight = Math.max(node.degree, relations, node.module?.internal ?? 0);
  const base: Record<BrainCategory, number> = {
    project: 9,
    module: 6,
    file: 2.5,
    knowledge: 4,
    shared: 4,
    decision: 4,
    harness: 4,
    external: 4
  };
  return base[node.category] + Math.min(MAX_DEGREE_SIZE, 1.6 * Math.log2(1 + weight));
}

const level = (node: BrainNode) => (node.category === 'project' ? 0 : node.category === 'file' ? 2 : 1);

function seedPositions(graph: BrainGraph, previous: ReadonlyMap<string, Position>): Map<string, SimNode> {
  const nodes = new Map<string, SimNode>();
  const relations = new Map<string, number>();
  for (const edge of graph.edges) {
    if (edge.kind === 'contains') continue;
    relations.set(edge.source, (relations.get(edge.source) ?? 0) + 1);
    relations.set(edge.target, (relations.get(edge.target) ?? 0) + 1);
  }

  // Os pais primeiro: o arquivo nasce em volta do módulo, onde quer que o módulo esteja.
  const ordered = [...graph.nodes].sort((a, b) => level(a) - level(b));
  for (const node of ordered) {
    const radius = nodeSize(node, relations.get(node.id) ?? 0);
    const jitter = (hash(node.id) % 10000) / 10000;
    const kept = previous.get(node.id);
    let at: Position;
    if (node.id === PROJECT_NODE_ID) {
      at = [0, 0, 0];
    } else if (kept) {
      at = kept;
    } else if (node.category === 'file') {
      const parent = node.parentId === null ? undefined : nodes.get(node.parentId);
      const [dx, dy, dz] = direction(node.id);
      const reach = LAYOUT.fileRing * (0.6 + jitter);
      at = [(parent?.x ?? 0) + dx * reach, (parent?.y ?? 0) + dy * reach, (parent?.z ?? 0) + dz * reach];
    } else {
      const [dx, dy, dz] = direction(node.id);
      const reach = node.category === 'module' ? LAYOUT.moduleRing : LAYOUT.domainRing;
      at = [dx * reach, dy * reach, dz * reach];
    }
    nodes.set(node.id, {
      id: node.id,
      x: at[0],
      y: at[1],
      z: at[2],
      radius,
      ...(node.id === PROJECT_NODE_ID ? { fx: 0, fy: 0, fz: 0 } : {})
    });
  }
  return nodes;
}

/**
 * Posiciona o grafo em três dimensões com `d3-force-3d`: uma nuvem com volume, para a câmera poder girar em volta dela. A posição
 * é só de desenho e não diz nada sobre o projeto. Começa de onde os nós já estavam (abrir um módulo não embaralha o resto), converge em até `LAYOUT.maxIterations` passos e para.
 */
export function startLayout(graph: BrainGraph, previous: ReadonlyMap<string, Position> = new Map()): LayoutRun {
  const nodes = seedPositions(graph, previous);
  const list = [...nodes.values()];
  const links: SimLink[] = graph.edges
    .filter((edge) => nodes.has(edge.source) && nodes.has(edge.target))
    .map((edge) => {
      const structure = edge.kind === 'contains';
      const toFile = structure && nodes.get(edge.source)?.id !== PROJECT_NODE_ID;
      return {
        source: edge.source,
        target: edge.target,
        strength: structure ? LAYOUT.structureStrength : LAYOUT.relationStrength,
        distance: structure ? (toFile ? LAYOUT.fileRing : LAYOUT.moduleRing) : LAYOUT.moduleRing * 0.8
      };
    });

  const simulation = forceSimulation(list, 3)
    .randomSource(mulberry32(7))
    .alphaDecay(1 - Math.pow(0.001, 1 / LAYOUT.maxIterations))
    .velocityDecay(0.5)
    .force(
      'link',
      forceLink<SimNode, SimLink>(links)
        .id((node) => node.id)
        .strength((link) => link.strength)
        .distance((link) => link.distance)
    )
    .force(
      'charge',
      forceManyBody<SimNode>()
        .strength((node) => -8 - node.radius * 2)
        .theta(0.9)
    )
    // Sem isto a repulsão empurra o que tem poucas relações para longe, e o enquadramento encolhe o resto.
    .force('x', forceX<SimNode>(0).strength(LAYOUT.centering))
    .force('y', forceY<SimNode>(0).strength(LAYOUT.centering))
    .force('z', forceZ<SimNode>(0).strength(LAYOUT.centering))
    .force(
      'collide',
      forceCollide<SimNode>()
        .radius((node) => node.radius + 1.5)
        .iterations(1)
    )
    .stop();

  let iterations = 0;
  return {
    tick(count) {
      const steps = Math.min(count, LAYOUT.maxIterations - iterations);
      if (steps > 0) {
        simulation.tick(steps);
        iterations += steps;
      }
      return iterations >= LAYOUT.maxIterations;
    },
    positions: () => new Map(list.map((node) => [node.id, [node.x, node.y, node.z] as const])),
    get done() {
      return iterations >= LAYOUT.maxIterations;
    },
    get iterations() {
      return iterations;
    }
  };
}

/** O layout inteiro de uma vez: para testes e para quem não precisa fatiar. */
export function computeLayout(
  graph: BrainGraph,
  previous?: ReadonlyMap<string, Position>
): ReadonlyMap<string, Position> {
  const run = startLayout(graph, previous);
  run.tick(LAYOUT.maxIterations);
  return run.positions();
}
