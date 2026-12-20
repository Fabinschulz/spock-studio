import type { BrainPalette } from './brain-renderer';

const to8 = (channel: number) => Math.max(0, Math.min(255, Math.round(channel)));

/**
 * Lê uma cor como o navegador a devolve de `getComputedStyle`: `rgb()`/`rgba()` ou, para `color-mix` e afins, `color(srgb r g b)`
 * com canais de 0 a 1. Outro espaço de cor não é adivinhado: devolve nulo.
 */
export function parseCssColor(text: string): number | null {
  const value = text.trim().toLowerCase();
  const rgb = /^rgba?\(\s*([\d.]+)[\s,]+([\d.]+)[\s,]+([\d.]+)/.exec(value);
  if (rgb) return (to8(Number(rgb[1])) << 16) | (to8(Number(rgb[2])) << 8) | to8(Number(rgb[3]));
  const srgb = /^color\(\s*srgb\s+([\d.]+)\s+([\d.]+)\s+([\d.]+)/.exec(value);
  if (srgb) return (to8(Number(srgb[1]) * 255) << 16) | (to8(Number(srgb[2]) * 255) << 8) | to8(Number(srgb[3]) * 255);
  const hex = /^#([\da-f]{6})/.exec(value);
  return hex ? Number.parseInt(hex[1] ?? '0', 16) : null;
}

const TOKENS: Record<keyof BrainPalette, string> = {
  background: '--color-surface-sunken',
  text: '--color-text',
  neutral: '--color-text-muted',
  accent: '--color-primary',
  warning: '--tone-warning-fg',
  danger: '--tone-danger-fg',
  info: '--tone-info-fg'
};

/** Em cores forçadas o sistema escolhe a paleta: o desenho usa só as cores de sistema, e o estado fica por conta da forma e da marca. */
const FORCED: Record<keyof BrainPalette, string> = {
  background: 'Canvas',
  text: 'CanvasText',
  neutral: 'CanvasText',
  accent: 'Highlight',
  warning: 'CanvasText',
  danger: 'CanvasText',
  info: 'CanvasText'
};

// Os mesmos valores dos tokens do tema escuro; o teste de contraste confere que não se afastam.
export const FALLBACK: BrainPalette = {
  background: 0x101010,
  text: 0xececec,
  neutral: 0xa0a0a0,
  accent: 0x33c1ba,
  warning: 0xe9b44c,
  danger: 0xf2766e,
  info: 0x8cc8f0
};

/**
 * As cores da cena vêm dos tokens do produto, resolvidos no elemento onde a cena mora, para que um tema novo as mude sem tocar
 * no desenho. Um token que o navegador não resolve cai na cor de reserva, que é a do tema atual.
 */
export function readPalette(element: HTMLElement, forcedColors = false): BrainPalette {
  const probe = element.ownerDocument.createElement('span');
  probe.style.display = 'none';
  element.appendChild(probe);
  try {
    const entries = (Object.keys(TOKENS) as (keyof BrainPalette)[]).map((key) => {
      // Em cores forçadas o `color` calculado ignora a variável e devolve a cor do sistema, então a cor de sistema é pedida pelo nome.
      probe.style.color = forcedColors ? FORCED[key] : `var(${TOKENS[key]})`;
      return [key, parseCssColor(getComputedStyle(probe).color) ?? FALLBACK[key]] as const;
    });
    return Object.fromEntries(entries) as unknown as BrainPalette;
  } finally {
    probe.remove();
  }
}
