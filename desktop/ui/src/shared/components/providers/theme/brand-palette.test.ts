import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';

import { describe, expect, it } from 'vitest';

import { brandPalette, lightBrandPalette, lightOverlay, overlay } from './brand-palette';
import { typography } from './typography';

const tokens = readFileSync(resolve(process.cwd(), 'src/shared/styles/_tokens.scss'), 'utf8');

const declared = (name: string): string => {
  const match = new RegExp(`--${name}:\\s*([^;]+);`).exec(tokens);
  if (!match) throw new Error(`token --${name} não encontrado`);
  return match[1]!.trim().toLowerCase();
};

/** A paleta em TypeScript (tema da Synthra) e os tokens SCSS são a mesma identidade: uma só fonte de verdade. */
describe('brandPalette × _tokens.scss', () => {
  it.each([
    ['teal400', 'cyan-400'],
    ['teal300', 'cyan-300'],
    ['background', 'charcoal-950'],
    ['surface', 'charcoal-900'],
    ['raised', 'charcoal-800'],
    ['text', 'ash-50'],
    ['textMuted', 'ash-300'],
    ['borderStrong', 'charcoal-400'],
    ['success', 'mint-400']
  ] as const)('%s coincide com --%s', (key, token) => {
    expect(brandPalette[key]).toBe(declared(token));
  });

  it('cor de texto sobre o primário e erro coincidem com os tokens semânticos', () => {
    expect(brandPalette.onPrimary).toBe(declared('color-on-primary'));
    expect(brandPalette.error).toBe(declared('color-error'));
    expect(brandPalette.warning).toBe(declared('tone-warning-fg'));
    expect(brandPalette.info).toBe(declared('tone-info-fg'));
  });

  it('o vidro das camadas flutuantes coincide com --color-overlay e --backdrop-overlay', () => {
    expect(overlay.background).toBe(declared('color-overlay'));
    expect(overlay.backdrop).toBe(declared('backdrop-overlay'));
  });

  it('a fonte do tema coincide com --font-sans', () => {
    expect(typography.fontFamily.toLowerCase()).toBe(declared('font-sans'));
  });
});

const lightTokens = tokens.slice(tokens.indexOf(":root[data-theme='light']"));

const declaredIn = (source: string, name: string): string => {
  const match = new RegExp(`--${name}:\\s*([^;]+);`).exec(source);
  if (!match) throw new Error(`token --${name} não encontrado no tema claro`);
  return match[1]!.trim().toLowerCase();
};

/** Contraste relativo WCAG entre duas cores hex. */
function contrast(foreground: string, background: string): number {
  const channel = (hex: string) =>
    [1, 3, 5].map((offset) => {
      const value = Number.parseInt(hex.slice(offset, offset + 2), 16) / 255;
      return value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4;
    });
  const luminance = (hex: string) => {
    const [r, g, b] = channel(hex);
    return 0.2126 * r! + 0.7152 * g! + 0.0722 * b!;
  };
  const lighter = Math.max(luminance(foreground), luminance(background));
  const darker = Math.min(luminance(foreground), luminance(background));
  return (lighter + 0.05) / (darker + 0.05);
}

describe('tema claro × _tokens.scss', () => {
  it.each([
    ['background', 'color-background'],
    ['surface', 'color-surface'],
    ['raised', 'color-surface-raised'],
    ['text', 'color-text'],
    ['textMuted', 'color-text-muted'],
    ['borderStrong', 'color-border-strong'],
    ['teal400', 'color-primary'],
    ['onPrimary', 'color-on-primary'],
    ['error', 'color-error'],
    ['success', 'color-success'],
    ['warning', 'tone-warning-fg'],
    ['info', 'tone-info-fg']
  ] as const)('%s coincide com --%s', (key, token) => {
    expect(lightBrandPalette[key]).toBe(declaredIn(lightTokens, token));
  });

  it('o vidro claro coincide com --color-overlay', () => {
    expect(lightOverlay.background).toBe(declaredIn(lightTokens, 'color-overlay'));
  });

  it('a borda de controle passa de 3:1 e o texto de 4,5:1 sobre o fundo', () => {
    expect(contrast(lightBrandPalette.borderStrong, lightBrandPalette.background)).toBeGreaterThanOrEqual(3);
    expect(contrast(lightBrandPalette.text, lightBrandPalette.background)).toBeGreaterThanOrEqual(4.5);
    expect(contrast(lightBrandPalette.textMuted, lightBrandPalette.surface)).toBeGreaterThanOrEqual(4.5);
  });
});
