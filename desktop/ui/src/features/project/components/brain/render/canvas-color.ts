import type { BrainNode } from '../../../domain/brain/brain-model';
import { nodeTone } from '../../../domain/brain/brain-scene';
import type { BrainPalette } from './brain-renderer';

export type Rgb = readonly [number, number, number];

export const clamp = (value: number, min = 0, max = 1) => Math.max(min, Math.min(max, value));
export const rgb = (hex: number): Rgb => [(hex >> 16) & 255, (hex >> 8) & 255, hex & 255];
export const rgba = ([r, g, b]: Rgb, alpha: number) => `rgba(${r},${g},${b},${clamp(alpha)})`;
export const lighten = ([r, g, b]: Rgb, amount: number): Rgb => [
  r + (255 - r) * amount,
  g + (255 - g) * amount,
  b + (255 - b) * amount
];

/** A cor do nó: o tom do alerta quando há, e sem alerta a hierarquia (projeto, módulo, arquivo). */
export function nodeColor(node: BrainNode, selected: boolean, palette: BrainPalette): Rgb {
  switch (nodeTone(node, selected)) {
    case 'selected':
      return rgb(palette.accent);
    case 'danger':
      return rgb(palette.danger);
    case 'warning':
      return rgb(palette.warning);
    case 'info':
      return rgb(palette.info);
    default: {
      // Sem alerta não é sem hierarquia: o projeto é o mais claro, o módulo um tom abaixo, o arquivo o mais discreto.
      const [text, neutral] = [rgb(palette.text), rgb(palette.neutral)];
      if (node.category === 'project') return text;
      return node.category === 'module'
        ? [(text[0] + neutral[0]) / 2, (text[1] + neutral[1]) / 2, (text[2] + neutral[2]) / 2]
        : neutral;
    }
  }
}
