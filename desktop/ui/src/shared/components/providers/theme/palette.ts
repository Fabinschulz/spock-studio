import { alpha } from '@mui/material/styles';

import { brandPalette, lightBrandPalette, lightVeil, veil } from './brand-palette';

type Brand = typeof brandPalette | typeof lightBrandPalette;
type Veil = typeof veil | typeof lightVeil;

function buildPalette(c: Brand, layer: Veil) {
  return {
    primary: { light: c.teal300, main: c.teal400, dark: c.teal300, contrastText: c.onPrimary },
    secondary: { light: c.teal300, main: c.teal400, dark: c.teal300, contrastText: c.onPrimary },
    background: { default: c.background, paper: c.surface },
    text: { primary: c.text, secondary: c.textMuted },
    divider: c.line,
    error: { main: c.error },
    success: { main: c.success },
    warning: { main: c.warning },
    info: { main: c.info },
    brand: {
      lightest: alpha(c.teal400, 0.12),
      light: c.teal300,
      medium: c.teal400,
      dark: c.teal400,
      darkest: c.teal400
    },
    action: {
      hover: layer.hover,
      selected: layer.selected,
      focus: alpha(c.teal400, 0.16),
      disabledBackground: layer.disabledFill,
      disabled: layer.disabledText,
      active: layer.activeIcon
    }
  };
}

export const palette = buildPalette(brandPalette, veil);
export const lightPalette = buildPalette(lightBrandPalette, lightVeil);
