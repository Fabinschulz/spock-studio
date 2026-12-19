import { describe, expect, it } from 'vitest';

import type { BrainCategory, BrainNode } from '../../../../domain/brain/brain-model';
import type { Position } from '../../../../domain/brain/brain-layout';
import { createCamera, project } from '../../../../components/brain/render/brain-camera';
import { pickNode } from '../../../../components/brain/render/canvas-hit-test';
import { buildCanvasScene, pointOf } from '../../../../components/brain/render/canvas-scene';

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

const STAGE = { width: 800, height: 600 };
const IDS = ['near', 'far', 'hidden'];

const scene = (visible = new Set(IDS)) =>
  buildCanvasScene({
    graph: {
      nodes: IDS.map((id) => node(id)),
      edges: [],
      linksCut: 0,
      harnessGaps: [],
      filesListedAll: true
    },
    positions: new Map<string, Position>([
      ['near', [10, 0, 0]],
      ['far', [-30, 20, 0]],
      ['hidden', [0, -30, 0]]
    ]),
    visible,
    selectedId: null,
    depths: null
  });

const screenOf = (target: ReturnType<typeof scene>, index: number) =>
  project(createCamera(), pointOf(target, index, 1), STAGE.width, STAGE.height);

describe('nó sob o cursor', () => {
  it('acha o nó no ponto onde ele foi desenhado', () => {
    const target = scene();
    const { x, y } = screenOf(target, 0);

    expect(pickNode(target, createCamera(), 1, STAGE, x, y)).toBe('near');
  });

  it('tolera alguns pixels de distância, mas não o palco inteiro', () => {
    const target = scene();
    const { x, y } = screenOf(target, 0);

    expect(pickNode(target, createCamera(), 1, STAGE, x + 6, y)).toBe('near');
    expect(pickNode(target, createCamera(), 1, STAGE, x + 200, y + 200)).toBeNull();
  });

  it('o que os filtros escondem não pode ser escolhido', () => {
    const target = scene(new Set(['near', 'far']));
    const { x, y } = screenOf(target, 2);

    expect(pickNode(target, createCamera(), 1, STAGE, x, y)).toBeNull();
  });

  it('com dois no alcance, ganha o mais perto do cursor', () => {
    const target = scene();
    const first = screenOf(target, 0);
    const second = screenOf(target, 1);

    expect(pickNode(target, createCamera(), 1, STAGE, second.x, second.y)).toBe('far');
    expect(pickNode(target, createCamera(), 1, STAGE, first.x, first.y)).toBe('near');
  });

  it('na entrada, mede onde o nó está agora e não onde vai parar', () => {
    const target = scene();
    const final = screenOf(target, 0);

    expect(pickNode(target, createCamera(), 0, STAGE, final.x, final.y)).not.toBe('near');
    expect(pickNode(target, createCamera(), 0, STAGE, STAGE.width / 2, STAGE.height / 2)).not.toBeNull();
  });
});
