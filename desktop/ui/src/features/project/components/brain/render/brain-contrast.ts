/**
 * Contraste do desenho do mapa, por cálculo (WCAG 2.2): a razão entre duas cores, a composição de uma cor translúcida sobre o fundo e a
 * menor opacidade que ainda alcança a razão pedida. É matemática pura, para o teste medir os dois temas sem navegador.
 */

export type Rgb = readonly [number, number, number];

/** 1.4.11: elementos gráficos que carregam informação. */
export const MIN_GRAPHIC_RATIO = 3;
/** 1.4.3: texto normal. */
export const MIN_TEXT_RATIO = 4.5;

const channel = (value: number) => {
  const s = value / 255;
  return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4;
};

export const luminance = ([r, g, b]: Rgb) => 0.2126 * channel(r) + 0.7152 * channel(g) + 0.0722 * channel(b);

export function contrastRatio(a: Rgb, b: Rgb): number {
  const [la, lb] = [luminance(a), luminance(b)];
  return (Math.max(la, lb) + 0.05) / (Math.min(la, lb) + 0.05);
}

/** A cor que o olho vê quando `fg`, com a opacidade dada, é pintada sobre `bg`. */
export const composite = (fg: Rgb, alpha: number, bg: Rgb): Rgb => [
  fg[0] * alpha + bg[0] * (1 - alpha),
  fg[1] * alpha + bg[1] * (1 - alpha),
  fg[2] * alpha + bg[2] * (1 - alpha)
];

/** A razão de `fg` pintado com `alpha` sobre `bg`. */
export const contrastAt = (fg: Rgb, alpha: number, bg: Rgb) => contrastRatio(composite(fg, alpha, bg), bg);

/** A menor opacidade (em passos de 0,01) em que `fg` sobre `bg` alcança `ratio`; nulo se nem opaca alcança. */
export function minAlpha(fg: Rgb, bg: Rgb, ratio: number): number | null {
  for (let step = 0; step <= 100; step += 1) if (contrastAt(fg, step / 100, bg) >= ratio) return step / 100;
  return null;
}
