import { readFileSync } from 'node:fs';
import { resolve as resolvePath } from 'node:path';

import { EDGE_STYLE, edgeAlpha } from '../../components/brain/render/canvas-draw-edges';
import { RING_HOVER_ALPHA } from '../../components/brain/render/canvas-draw-nodes';
import {
  composite,
  contrastAt,
  contrastRatio,
  MIN_GRAPHIC_RATIO,
  MIN_TEXT_RATIO,
  type Rgb
} from '../../components/brain/render/brain-contrast';
import type { BrainPalette } from '../../components/brain/render/brain-renderer';
import { VIEW } from '../../components/brain/render/canvas-view';

export type ThemeName = 'escuro' | 'claro';

export interface Measure {
  element: string;
  ratio: number;
  required: number;
}

type Scope = Map<string, string>;

const source = readFileSync(resolvePath(process.cwd(), 'src/shared/styles/_tokens.scss'), 'utf8');

function declarations(block: string): Scope {
  const scope: Scope = new Map();
  for (const match of block.matchAll(/--([\w-]+):\s*([^;]+);/g))
    scope.set(match[1]!, match[2]!.replace(/\s+/g, ' ').trim());
  return scope;
}

const lightAt = source.indexOf(":root[data-theme='light']");
const dark = declarations(source.slice(source.indexOf(':root {'), lightAt));
// O tema claro redefine os nomes semânticos e herda o resto do escuro, como o CSS faz.
const light: Scope = new Map([...dark, ...declarations(source.slice(lightAt))]);

function resolveToken(name: string, scope: Scope, depth = 0): string {
  const value = scope.get(name);
  if (value === undefined) throw new Error(`token --${name} não encontrado`);
  const ref = /^var\(\s*--([\w-]+)\s*\)$/.exec(value);
  if (ref) {
    if (depth > 8) throw new Error(`referência circular em --${name}`);
    return resolveToken(ref[1]!, scope, depth + 1);
  }
  return value;
}

export function rgbOf(hex: string): Rgb {
  const match = /^#([0-9a-f]{6})$/i.exec(hex);
  if (!match) throw new Error(`cor não reconhecida: ${hex}`);
  const n = parseInt(match[1]!, 16);
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255];
}

const token = (scope: Scope, name: string) => rgbOf(resolveToken(name, scope));

/** A paleta que o desenho lê dos tokens do tema (a mesma tabela de `brain-palette`). */
export function paletteOf(name: ThemeName): BrainPalette {
  const scope = name === 'escuro' ? dark : light;
  const pack = ([r, g, b]: Rgb) => (r << 16) | (g << 8) | b;
  return {
    background: pack(token(scope, 'color-surface-sunken')),
    text: pack(token(scope, 'color-text')),
    neutral: pack(token(scope, 'color-text-muted')),
    accent: pack(token(scope, 'color-primary')),
    warning: pack(token(scope, 'tone-warning-fg')),
    danger: pack(token(scope, 'tone-danger-fg')),
    info: pack(token(scope, 'tone-info-fg'))
  };
}

const unpack = (hex: number): Rgb => [(hex >> 16) & 255, (hex >> 8) & 255, hex & 255];

/** O fundo do palco no ponto mais claro do clarão central (9% da cor da marca sobre o fundo rebaixado): o pior caso. */
export function stageBackground(name: ThemeName): Rgb {
  const palette = paletteOf(name);
  return composite(unpack(palette.accent), 0.09, unpack(palette.background));
}

const mean = (a: Rgb, b: Rgb): Rgb => [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2, (a[2] + b[2]) / 2];

/** Cada elemento gráfico e de texto do desenho, com a razão medida no tema e a que a WCAG pede. */
export function measureTheme(name: ThemeName): Measure[] {
  const palette = paletteOf(name);
  const bg = stageBackground(name);
  const colors = {
    text: unpack(palette.text),
    neutral: unpack(palette.neutral),
    accent: unpack(palette.accent),
    warning: unpack(palette.warning),
    danger: unpack(palette.danger),
    info: unpack(palette.info),
    background: unpack(palette.background)
  };
  const floor = VIEW.graphicFloor;
  const rows: Measure[] = [];
  const graphic = (element: string, ratio: number) => rows.push({ element, ratio, required: MIN_GRAPHIC_RATIO });

  for (const group of Object.keys(EDGE_STYLE) as (keyof typeof EDGE_STYLE)[]) {
    const color = group === 'linked' ? colors.accent : colors.neutral;
    graphic(`ligação ${group}`, contrastAt(color, edgeAlpha(group, false, floor), bg));
    if (group !== 'linked') graphic(`ligação ${group}, recuada`, contrastAt(color, edgeAlpha(group, true, floor), bg));
  }

  const nodes: [string, Rgb][] = [
    ['nó sem alerta (arquivo)', colors.neutral],
    ['nó sem alerta (módulo)', mean(colors.text, colors.neutral)],
    ['nó do projeto', colors.text],
    ['nó com violação', colors.danger],
    ['nó desatualizado', colors.warning],
    ['nó de fonte externa', colors.info]
  ];
  for (const [element, color] of nodes) graphic(`${element}, no piso de opacidade`, contrastAt(color, floor, bg));
  graphic('nó selecionado, sempre opaco', contrastRatio(colors.accent, bg));

  graphic('anel do item escolhido', contrastAt(colors.text, 0.9, bg));
  graphic('anel do item sob o cursor', contrastAt(colors.text, RING_HOVER_ALPHA, bg));
  graphic('marca de violação (disco)', contrastRatio(colors.danger, bg));
  graphic('marca de violação (exclamação sobre o disco)', contrastRatio(colors.background, colors.danger));
  graphic('marca de desatualizado (relógio)', contrastRatio(colors.warning, colors.background));

  // O fundo da pílula é o do palco a 88% sobre o que estiver atrás; o pior atrás é o traço ou o nó mais próximo do texto em luminância.
  const pillText = (behind: Rgb) => contrastRatio(colors.text, composite(colors.background, 0.88, behind));
  const behindWorst = Math.min(pillText(colors.text), pillText(colors.neutral), pillText(colors.accent), pillText(bg));
  rows.push({ element: 'texto do rótulo sobre a pílula', ratio: behindWorst, required: MIN_TEXT_RATIO });
  const dot = (color: Rgb) => contrastRatio(color, composite(colors.background, 0.88, bg));
  graphic(
    'ponto de cor do rótulo',
    Math.min(dot(colors.neutral), dot(colors.danger), dot(colors.warning), dot(colors.info))
  );
  return rows;
}
