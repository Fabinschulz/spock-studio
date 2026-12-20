import { describe, expect, it } from 'vitest';

import {
  composite,
  contrastAt,
  contrastRatio,
  luminance,
  MIN_GRAPHIC_RATIO,
  minAlpha
} from '../../../../components/brain/render/brain-contrast';
import { FALLBACK } from '../../../../components/brain/render/brain-palette';
import { edgeAlpha, EDGE_STYLE } from '../../../../components/brain/render/canvas-draw-edges';
import { VIEW } from '../../../../components/brain/render/canvas-view';
import {
  measureTheme,
  paletteOf,
  rgbOf,
  stageBackground,
  type ThemeName
} from '../../../support/brain-contrast-measure';

describe('contraste, as contas', () => {
  it('preto sobre branco dá 21:1, e uma cor sobre ela mesma dá 1:1', () => {
    expect(contrastRatio([0, 0, 0], [255, 255, 255])).toBeCloseTo(21, 5);
    expect(contrastRatio([120, 130, 140], [120, 130, 140])).toBeCloseTo(1, 5);
  });

  it('a razão não depende de qual das duas é a mais clara', () => {
    expect(contrastRatio([10, 10, 10], [200, 200, 200])).toBeCloseTo(contrastRatio([200, 200, 200], [10, 10, 10]), 10);
  });

  it('a luminância segue a fórmula da WCAG: branco 1, preto 0, cinza médio perto de 0,216', () => {
    expect(luminance([255, 255, 255])).toBeCloseTo(1, 10);
    expect(luminance([0, 0, 0])).toBe(0);
    expect(luminance([128, 128, 128])).toBeCloseTo(0.2159, 3);
  });

  it('a composição mistura canal a canal e fica no fundo com opacidade zero', () => {
    expect(composite([200, 100, 0], 0.5, [0, 100, 200])).toEqual([100, 100, 100]);
    expect(composite([200, 100, 0], 0, [1, 2, 3])).toEqual([1, 2, 3]);
    expect(composite([200, 100, 0], 1, [1, 2, 3])).toEqual([200, 100, 0]);
  });

  it('a menor opacidade que alcança a razão pedida é a primeira do passo que passa, e mais opaco nunca piora', () => {
    const fg: [number, number, number] = [160, 160, 160];
    const bg: [number, number, number] = [16, 16, 16];
    const alpha = minAlpha(fg, bg, MIN_GRAPHIC_RATIO);

    expect(alpha).not.toBeNull();
    expect(contrastAt(fg, alpha!, bg)).toBeGreaterThanOrEqual(MIN_GRAPHIC_RATIO);
    expect(contrastAt(fg, alpha! - 0.01, bg)).toBeLessThan(MIN_GRAPHIC_RATIO);
    expect(contrastAt(fg, 1, bg)).toBeGreaterThanOrEqual(contrastAt(fg, alpha!, bg));
  });

  it('uma cor que nem opaca alcança a razão devolve nulo', () => {
    expect(minAlpha([120, 120, 120], [128, 128, 128], MIN_GRAPHIC_RATIO)).toBeNull();
  });
});

const THEMES: ThemeName[] = ['escuro', 'claro'];

describe.each(THEMES)('contraste do desenho no tema %s', (theme) => {
  it('todo elemento gráfico passa de 3:1 e todo texto de 4,5:1, sobre o pior ponto do palco', () => {
    const failing = measureTheme(theme)
      .filter((row) => row.ratio < row.required)
      .map((row) => `${row.element}: ${row.ratio.toFixed(2)}:1 (pede ${row.required}:1)`);

    expect(failing).toEqual([]);
  });

  it('o piso de opacidade é o menor valor redondo que serve ao cinza neutro, o pior caso, com folga', () => {
    const palette = paletteOf(theme);
    const neutral: [number, number, number] = [
      (palette.neutral >> 16) & 255,
      (palette.neutral >> 8) & 255,
      palette.neutral & 255
    ];
    const needed = minAlpha(neutral, stageBackground(theme), MIN_GRAPHIC_RATIO)!;

    expect(VIEW.graphicFloor).toBeGreaterThan(needed);
    expect(VIEW.graphicFloor - needed).toBeLessThan(0.15);
  });
});

describe('o desenho e o piso', () => {
  it('nenhuma ligação ativa fica abaixo do piso, mesmo recuada', () => {
    for (const group of Object.keys(EDGE_STYLE) as (keyof typeof EDGE_STYLE)[]) {
      expect(edgeAlpha(group, false, VIEW.graphicFloor)).toBeGreaterThanOrEqual(VIEW.graphicFloor);
      expect(edgeAlpha(group, true, VIEW.graphicFloor)).toBeGreaterThanOrEqual(VIEW.graphicFloor);
    }
  });

  it('com contraste alto o traço fica pleno', () => {
    for (const group of Object.keys(EDGE_STYLE) as (keyof typeof EDGE_STYLE)[]) {
      expect(edgeAlpha(group, true, VIEW.graphicFloorStrong)).toBe(1);
    }
  });

  it('o recuo ainda separa o que está em foco: o ligado ao item escolhido é mais opaco que o recuado', () => {
    expect(edgeAlpha('detected', false, VIEW.graphicFloor)).toBeGreaterThan(
      edgeAlpha('detected', true, VIEW.graphicFloor)
    );
  });

  it('a cor de reserva da paleta é a do tema escuro, lida dos tokens', () => {
    const dark = paletteOf('escuro');

    expect(FALLBACK).toEqual(dark);
  });

  it('lê as cores em hexadecimal dos tokens', () => {
    expect(rgbOf('#101010')).toEqual([16, 16, 16]);
    expect(() => rgbOf('rgb(1 2 3)')).toThrow();
  });
});
