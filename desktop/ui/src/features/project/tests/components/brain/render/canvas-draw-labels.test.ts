import { describe, expect, it } from 'vitest';

import type { BrainCategory, BrainNode } from '../../../../domain/brain/brain-model';
import type { Projected } from '../../../../components/brain/render/brain-camera';
import { clip, labeledAtDistance, overlaps, type Box } from '../../../../components/brain/render/canvas-draw-labels';
import { VIEW } from '../../../../components/brain/render/canvas-view';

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

const item = (category: BrainCategory, f: number) => ({
  node: node('n', category),
  index: 0,
  p: { off: false, x: 0, y: 0, z: 0, zc: 1, f } as Projected
});

describe('rótulos', () => {
  it('uma caixa só cobre outra quando as duas se sobrepõem de fato; encostar não cobre', () => {
    const taken: Box[] = [[0, 0, 10, 10]];

    expect(overlaps([5, 5, 15, 15], taken)).toBe(true);
    expect(overlaps([10, 0, 20, 10], taken)).toBe(false);
    expect(overlaps([0, 10, 10, 20], taken)).toBe(false);
    expect(overlaps([20, 20, 30, 30], taken)).toBe(false);
    expect(overlaps([5, 5, 15, 15], [])).toBe(false);
  });

  it('corta o texto longo com reticências, no limite exato', () => {
    expect(clip('curto', 40)).toBe('curto');
    expect(clip('a'.repeat(40), 40)).toBe('a'.repeat(40));
    expect(clip('a'.repeat(41), 40)).toBe(`${'a'.repeat(39)}…`);
  });

  it('projeto e módulo têm rótulo de longe; arquivo só depois do zoom', () => {
    expect(labeledAtDistance(item('project', 0.1))).toBe(true);
    expect(labeledAtDistance(item('module', 0.1))).toBe(true);
    expect(labeledAtDistance(item('file', VIEW.labelZoom - 0.01))).toBe(false);
    expect(labeledAtDistance(item('file', VIEW.labelZoom))).toBe(true);
    expect(labeledAtDistance(item('decision', 99))).toBe(false);
  });
});
