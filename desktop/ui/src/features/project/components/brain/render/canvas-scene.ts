import { nodeSize } from '../../../domain/brain/brain-layout';
import type { BrainEdge, BrainNode } from '../../../domain/brain/brain-model';
import { lineStyle } from '../../../domain/brain/brain-scene';
import { CAMERA, worldScale, type Projected, type Vec3 } from './brain-camera';
import type { BrainSceneModel } from './brain-renderer';
import { clamp } from './canvas-color';

/** O tamanho do palco em pixels de CSS. */
export interface Stage {
  width: number;
  height: number;
}

export type EdgeGroup = 'structure' | 'detected' | 'declared' | 'broken' | 'linked';

/** A cena pronta para desenhar: nós na ordem do modelo, com posição e raio no mundo, e as ligações já agrupadas por estilo. */
export interface CanvasScene {
  model: BrainSceneModel;
  nodes: BrainNode[];
  ids: string[];
  /** Posição de cada nó no mundo, sem a animação de entrada. */
  base: Vec3[];
  /** Raio de cada nó, em unidades do mundo. */
  radii: number[];
  /** Por grupo de linha: pares de índices de nó. */
  edges: Map<EdgeGroup, [number, number][]>;
}

const groupOf = (edge: BrainEdge, linked: boolean): EdgeGroup => (linked ? 'linked' : lineStyle(edge));

function countRelations(model: BrainSceneModel): Map<string, number> {
  const relations = new Map<string, number>();
  for (const edge of model.graph.edges) {
    if (edge.kind === 'contains') continue;
    relations.set(edge.source, (relations.get(edge.source) ?? 0) + 1);
    relations.set(edge.target, (relations.get(edge.target) ?? 0) + 1);
  }
  return relations;
}

function groupEdges(model: BrainSceneModel, indexOf: ReadonlyMap<string, number>): Map<EdgeGroup, [number, number][]> {
  const edges = new Map<EdgeGroup, [number, number][]>();
  for (const edge of model.graph.edges) {
    const from = indexOf.get(edge.source);
    const to = indexOf.get(edge.target);
    // Filtrar esconde: uma aresta só aparece quando os dois lados passam.
    if (from === undefined || to === undefined || !model.visible.has(edge.source) || !model.visible.has(edge.target))
      continue;
    const linked = model.selectedId !== null && (edge.source === model.selectedId || edge.target === model.selectedId);
    // Uma ligação com ponta esmaecida só aparece quando toca o item escolhido: o resto polui o que o período destacou.
    if (!linked && (model.faded?.has(edge.source) || model.faded?.has(edge.target))) continue;
    const group = groupOf(edge, linked);
    const list = edges.get(group) ?? [];
    list.push([from, to]);
    edges.set(group, list);
  }
  return edges;
}

export function buildCanvasScene(model: BrainSceneModel): CanvasScene {
  const nodes = model.graph.nodes.filter((node) => model.positions.has(node.id));
  const indexOf = new Map(nodes.map((node, index) => [node.id, index]));
  const scale = worldScale(model.positions);
  const relations = countRelations(model);
  const base = nodes.map((node): Vec3 => {
    const at = model.positions.get(node.id) ?? [0, 0, 0];
    return [at[0] * scale, at[1] * scale, at[2] * scale];
  });
  const radii = nodes.map((node) => nodeSize(node, relations.get(node.id) ?? 0) * scale);
  return { model, nodes, ids: nodes.map((node) => node.id), base, radii, edges: groupEdges(model, indexOf) };
}

/** A posição do nó no mundo, com a animação de entrada: `k` vai de 0 (no centro) a 1 (no lugar). */
export function pointOf(scene: CanvasScene, index: number, k: number): Vec3 {
  const at = scene.base[index] ?? [0, 0, 0];
  return [at[0] * k, at[1] * k, at[2] * k];
}

/** O raio do nó na tela, em pixels: o do mundo na escala do palco e da perspectiva, entre 2 e 28. */
export const pixelRadius = (scene: CanvasScene, index: number, p: Projected, { width, height }: Stage): number =>
  clamp((scene.radii[index] ?? 0) * Math.min(width, height) * CAMERA.fill * p.f, 2, 28);
