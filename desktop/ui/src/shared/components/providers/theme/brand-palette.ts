// Fonte de verdade: shared/styles/_tokens.scss (brand-palette.test.ts falha se divergirem).
export const brandPalette = {
  teal400: '#33c1ba',
  teal300: '#4fd3cc',
  onPrimary: '#06201f',
  background: '#151515',
  surface: '#1b1b1b',
  raised: '#232323',
  text: '#ececec',
  textMuted: '#a0a0a0',
  line: 'rgba(255, 255, 255, 0.08)',
  borderStrong: '#737373',
  error: '#f2766e',
  success: '#7bd88f',
  warning: '#e9b44c',
  info: '#8cc8f0'
} as const;

/** Espelho semântico do tema claro (`[data-theme='light']` em _tokens.scss). O teal fica mais escuro para texto e botão sobre fundo claro. */
export const lightBrandPalette = {
  teal400: '#0e7c74',
  teal300: '#0b645d',
  onPrimary: '#f4fffe',
  background: '#f4f5f5',
  surface: '#ffffff',
  raised: '#e7e9e9',
  text: '#1a1a1a',
  textMuted: '#4a4a4a',
  line: 'rgba(0, 0, 0, 0.12)',
  borderStrong: '#5c5c5c',
  error: '#b42318',
  success: '#1b7a3d',
  warning: '#7a4e00',
  info: '#0a5278'
} as const;

export const lightOverlay = {
  background: 'rgb(255 255 255 / 0.92)',
  backdrop: 'blur(18px)'
} as const;

export const lightVeil = {
  hover: 'rgba(0, 0, 0, 0.04)',
  selected: 'rgba(0, 0, 0, 0.08)',
  disabledFill: 'rgba(0, 0, 0, 0.06)',
  disabledText: 'rgba(26, 26, 26, 0.38)',
  activeIcon: 'rgba(26, 26, 26, 0.56)'
} as const;

// Camada flutuante (diálogo, menu, dica): o mesmo vidro de --color-overlay e --backdrop-overlay.
export const overlay = {
  background: 'rgb(22 23 27 / 0.8)',
  backdrop: 'blur(18px)'
} as const;

// Véus translúcidos sobre qualquer superfície: o realce de hover e de seleção é neutro, sem tinta de cor.
export const veil = {
  hover: 'rgba(255, 255, 255, 0.06)',
  selected: 'rgba(255, 255, 255, 0.1)',
  disabledFill: 'rgba(255, 255, 255, 0.08)',
  disabledText: 'rgba(236, 236, 236, 0.38)',
  activeIcon: 'rgba(236, 236, 236, 0.56)'
} as const;
