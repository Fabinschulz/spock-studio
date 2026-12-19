import { describe, expect, it } from 'vitest';

import type { BrainCategory, BrainNode } from '../../../../domain/brain/brain-model';
import type { BrainPalette } from '../../../../components/brain/render/brain-renderer';
import { clamp, lighten, nodeColor, rgb, rgba } from '../../../../components/brain/render/canvas-color';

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

const palette: BrainPalette = {
  background: 0x000000,
  text: 0xffffff,
  neutral: 0x808080,
  accent: 0x0000ff,
  warning: 0xffaa00,
  danger: 0xff0000,
  info: 0x00ffff
};

describe('cores do canvas', () => {
  it('separa o hexadecimal em canais e monta o rgba com a opacidade presa entre 0 e 1', () => {
    expect(rgb(0x38bdf8)).toEqual([0x38, 0xbd, 0xf8]);
    expect(rgba([1, 2, 3], 0.5)).toBe('rgba(1,2,3,0.5)');
    expect(rgba([1, 2, 3], 4)).toBe('rgba(1,2,3,1)');
    expect(rgba([1, 2, 3], -1)).toBe('rgba(1,2,3,0)');
  });

  it('clareia em direção ao branco', () => {
    expect(lighten([0, 100, 255], 0)).toEqual([0, 100, 255]);
    expect(lighten([0, 100, 255], 1)).toEqual([255, 255, 255]);
    expect(clamp(5, 2, 28)).toBe(5);
    expect(clamp(50, 2, 28)).toBe(28);
  });
});

describe('cor do nó', () => {
  it('o alerta manda: escolhido, violação, desatualizado e externo têm cor própria', () => {
    const file = node('f');

    expect(nodeColor(file, true, palette)).toEqual(rgb(palette.accent));
    expect(
      nodeColor({ ...file, evidence: { commits: 0, violations: 1, anchored: 0, pullRequests: 0 } }, false, palette)
    ).toEqual(rgb(palette.danger));
    expect(nodeColor({ ...file, outdated: true }, false, palette)).toEqual(rgb(palette.warning));
    expect(nodeColor(node('x', 'external'), false, palette)).toEqual(rgb(palette.info));
  });

  it('sem alerta, a hierarquia: projeto o mais claro, módulo um tom abaixo, arquivo o mais discreto', () => {
    expect(nodeColor(node('p', 'project'), false, palette)).toEqual(rgb(palette.text));
    expect(nodeColor(node('m', 'module'), false, palette)).toEqual([191.5, 191.5, 191.5]);
    expect(nodeColor(node('f', 'file'), false, palette)).toEqual(rgb(palette.neutral));
    expect(nodeColor(node('k', 'knowledge'), false, palette)).toEqual(rgb(palette.neutral));
  });
});
