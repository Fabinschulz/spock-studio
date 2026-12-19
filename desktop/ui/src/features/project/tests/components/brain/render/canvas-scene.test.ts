import { describe, expect, it } from 'vitest';

import type { BrainCategory, BrainEdge, BrainNode } from '../../../../domain/brain/brain-model';
import type { Position } from '../../../../domain/brain/brain-layout';
import { CAMERA } from '../../../../components/brain/render/brain-camera';
import type { BrainSceneModel } from '../../../../components/brain/render/brain-renderer';
import { buildCanvasScene, pixelRadius, pointOf } from '../../../../components/brain/render/canvas-scene';

const node = (id: string, category: BrainCategory = 'file'): BrainNode => ({
  id,
  category,
  label: id,
  detail: null,
  parentId: null,
  degree: 0,
  evidence: null,
  indexedAt: null,
  outdated: false,
  gaps: [],
  file: null,
  module: null,
  harness: null,
  text: null,
  origin: null
});

const edge = (source: string, target: string, kind: BrainEdge['kind'], proof: BrainEdge['proof']): BrainEdge => ({
  id: `${source}>${target}`,
  source,
  target,
  kind,
  proof,
  count: 1
});

const IDS = ['a', 'b', 'c', 'd'];

function model(overrides: Partial<BrainSceneModel> = {}): BrainSceneModel {
  return {
    graph: {
      nodes: IDS.map((id) => node(id)),
      edges: [
        edge('a', 'b', 'contains', 'structure'),
        edge('b', 'c', 'imports', 'detected'),
        edge('c', 'd', 'anchors', 'declared'),
        edge('a', 'd', 'anchors', 'broken')
      ],
      linksCut: 0,
      harnessGaps: [],
      filesListedAll: true
    },
    positions: new Map(IDS.map((id, i): [string, Position] => [id, [i * 0.1, 0, 0]])),
    visible: new Set(IDS),
    selectedId: null,
    depths: null,
    ...overrides
  };
}

const pairsOf = (scene: ReturnType<typeof buildCanvasScene>) => Object.fromEntries(scene.edges);

describe('cena do canvas', () => {
  it('só entram os nós que têm posição, e ids, posições e raios andam juntos', () => {
    const positions = new Map<string, Position>([
      ['a', [0, 0, 0]],
      ['c', [0.2, 0, 0]]
    ]);

    const scene = buildCanvasScene(model({ positions }));

    expect(scene.ids).toEqual(['a', 'c']);
    expect(scene.base).toHaveLength(2);
    expect(scene.radii).toHaveLength(2);
  });

  it('agrupa as ligações pelo traço e guarda índices de nó, não ids', () => {
    const scene = buildCanvasScene(model());

    expect(pairsOf(scene)).toEqual({
      structure: [[0, 1]],
      detected: [[1, 2]],
      declared: [[2, 3]],
      broken: [[0, 3]]
    });
  });

  it('uma ligação só aparece quando os dois lados passam pelos filtros', () => {
    const scene = buildCanvasScene(model({ visible: new Set(['a', 'b', 'c']) }));

    expect(pairsOf(scene)).toEqual({ structure: [[0, 1]], detected: [[1, 2]] });
  });

  it('as ligações do item escolhido viram um grupo à parte', () => {
    const scene = buildCanvasScene(model({ selectedId: 'c' }));

    expect(pairsOf(scene)).toEqual({
      structure: [[0, 1]],
      broken: [[0, 3]],
      linked: [
        [1, 2],
        [2, 3]
      ]
    });
  });

  it('ligação com ponta esmaecida some, a não ser que toque o item escolhido', () => {
    const faded = new Set(['b']);

    expect(pairsOf(buildCanvasScene(model({ faded })))).toEqual({ declared: [[2, 3]], broken: [[0, 3]] });
    expect(pairsOf(buildCanvasScene(model({ faded, selectedId: 'b' })))).toEqual({
      declared: [[2, 3]],
      broken: [[0, 3]],
      linked: [
        [0, 1],
        [1, 2]
      ]
    });
  });

  it('o raio no mundo cresce com as relações de código, e a contenção não conta', () => {
    const base = buildCanvasScene(
      model({ graph: { ...model().graph, edges: [edge('a', 'b', 'contains', 'structure')] } })
    );
    const related = buildCanvasScene(
      model({ graph: { ...model().graph, edges: [edge('a', 'b', 'imports', 'detected')] } })
    );

    expect(related.radii[0]).toBeGreaterThan(base.radii[0]!);
    expect(related.radii[2]).toBe(base.radii[2]);
  });
});

describe('posição na entrada', () => {
  it('a animação de entrada leva o nó do centro ao lugar', () => {
    const scene = buildCanvasScene(model());
    const [x, y, z] = scene.base[2]!;

    expect(pointOf(scene, 2, 0)).toEqual([0, 0, 0]);
    expect(pointOf(scene, 2, 1)).toEqual([x, y, z]);
    expect(pointOf(scene, 2, 0.5)[0]).toBeCloseTo(x / 2);
  });

  it('um índice fora da cena fica na origem', () => {
    expect(pointOf(buildCanvasScene(model()), 99, 1)).toEqual([0, 0, 0]);
  });
});

describe('raio na tela', () => {
  const scene = buildCanvasScene(model());
  const near = { off: false, x: 0, y: 0, z: 0, zc: 1, f: 1 };

  it('fica entre 2 e 28 pixels', () => {
    expect(pixelRadius(scene, 0, { ...near, f: 0 }, { width: 800, height: 600 })).toBe(2);
    expect(pixelRadius(scene, 0, { ...near, f: 1000 }, { width: 800, height: 600 })).toBe(28);
  });

  it('segue a menor aresta do palco e a perspectiva', () => {
    const wide = pixelRadius(scene, 0, near, { width: 1600, height: 600 });
    const tall = pixelRadius(scene, 0, near, { width: 600, height: 1600 });
    const expected = (scene.radii[0] ?? 0) * 600 * CAMERA.fill;

    expect(wide).toBeCloseTo(Math.min(28, Math.max(2, expected)));
    expect(tall).toBe(wide);
  });
});
