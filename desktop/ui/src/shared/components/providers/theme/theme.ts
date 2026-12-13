import { initializeTheme } from '@mariliz/ui-kit';

import { components } from './components';
import { lightPalette, palette } from './palette';
import { typography } from './typography';

const shared = {
  typography,
  shape: { borderRadius: 6 },
  components
};

export const theme = initializeTheme({
  mode: 'dark',
  overrides: {
    // `brand` é um campo da Synthra fora da tipagem de PaletteOptions do MUI.
    palette: palette as never,
    ...shared
  }
});

export const lightTheme = initializeTheme({
  mode: 'light',
  overrides: {
    palette: lightPalette as never,
    ...shared
  }
});
