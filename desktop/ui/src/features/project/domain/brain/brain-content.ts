import type { BrainIndex } from './brain-graph';
import { MODULE_ROOT, nodeIds } from './brain-model';

/** Um trecho que a busca por conteúdo achou, como o motor o devolve (sem o corpo). */
export interface ContentHit {
  path: string;
  startLine: number;
  heading: string;
  stale: boolean;
}

/**
 * Onde o arquivo do trecho está no mapa agora:
 * - `inMap`: o arquivo é um nó, dá para escolhê-lo e marcá-lo no desenho;
 * - `closedModule`: o módulo dele ainda não foi aberto, então o arquivo não é um nó;
 * - `outsideCut`: o módulo está aberto, mas o mapa só traz os arquivos de maior grau e este ficou de fora.
 */
export type ContentHitPlace = 'inMap' | 'closedModule' | 'outsideCut';

export interface LocatedHit extends ContentHit {
  place: ContentHitPlace;
  /** O nó do arquivo, quando `inMap`. */
  nodeId: string | null;
  /** O módulo que contém o arquivo, como o motor o chama (`src/Loja`; `.` para a raiz). Nulo se o mapa não tem esse módulo. */
  moduleId: string | null;
}

/** O módulo do mapa que contém o caminho: o de nome mais longo que o abre (`src/Loja` antes de `src`), ou a raiz do projeto. */
export function moduleOfPath(index: BrainIndex, path: string): string | null {
  let best: string | null = null;
  let rootExists = false;
  for (const node of index.graph.nodes) {
    if (node.category !== 'module') continue;
    const id = node.id.slice('module:'.length);
    if (id === MODULE_ROOT) rootExists = true;
    else if (path.startsWith(`${id}/`) && (best === null || id.length > best.length)) best = id;
  }
  return best ?? (rootExists ? MODULE_ROOT : null);
}

export function locateHit(index: BrainIndex, hit: ContentHit): LocatedHit {
  const nodeId = nodeIds.file(hit.path);
  if (index.byId.has(nodeId)) return { ...hit, place: 'inMap', nodeId, moduleId: moduleOfPath(index, hit.path) };
  const moduleId = moduleOfPath(index, hit.path);
  const module = moduleId === null ? undefined : index.byId.get(nodeIds.module(moduleId));
  return { ...hit, place: module?.module?.loaded ? 'outsideCut' : 'closedModule', nodeId: null, moduleId };
}

export const locateHits = (index: BrainIndex, hits: readonly ContentHit[]): LocatedHit[] =>
  hits.map((hit) => locateHit(index, hit));

/** Onde um arquivo qualquer está no mapa agora (o que o impacto cita, não só o que a busca achou). */
export const locateFile = (index: BrainIndex, path: string): LocatedHit =>
  locateHit(index, { path, startLine: 1, heading: '', stale: false });

/** Quantos trechos estão em arquivos que o mapa não desenha agora (módulo fechado ou fora do recorte): o contador do mapa não os vê. */
export const contentOutsideMap = (located: readonly LocatedHit[]): number =>
  located.filter((hit) => hit.place !== 'inMap').length;

/** Os nós que a busca por conteúdo acende no mapa: só os arquivos que já são nós. */
export const contentNodeIds = (located: readonly LocatedHit[]): Set<string> =>
  new Set(located.flatMap((hit) => (hit.nodeId === null ? [] : [hit.nodeId])));
