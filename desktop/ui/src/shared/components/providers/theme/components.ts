import { lighten, type ThemeOptions } from '@mui/material/styles';

import { brandPalette as c, overlay, veil } from './brand-palette';
import { RouterLinkBehavior } from './router-link';

const overlaySurface = {
  backgroundColor: overlay.background,
  backdropFilter: overlay.backdrop,
  '@media (prefers-reduced-transparency: reduce)': { backgroundColor: c.raised, backdropFilter: 'none' }
};

export const components: ThemeOptions['components'] = {
  MuiLink: { defaultProps: { component: RouterLinkBehavior } },
  MuiButtonBase: {
    defaultProps: { LinkComponent: RouterLinkBehavior },
    styleOverrides: {
      // O MUI zera o `outline` do botão e deixa só uma ondulação cinza (1,5:1) como sinal de foco: abaixo dos 3:1 da WCAG
      // 2.4.11. O anel é o mesmo de `:focus-visible` em _base.scss e vale também para Radio, Checkbox e Switch.
      root: { '&.Mui-focusVisible': { outline: '2px solid var(--color-focus)', outlineOffset: 2 } }
    }
  },
  MuiButton: {
    defaultProps: { disableElevation: true },
    styleOverrides: {
      root: ({ ownerState }) => ({
        textTransform: 'none',
        minHeight: 34,
        // No alto contraste do Windows o preenchimento some e o botão principal vira texto solto, sem forma de botão
        // (WCAG 1.4.11): a borda de sistema o mantém reconhecível.
        ...(ownerState.variant === 'contained' && {
          '@media (forced-colors: active)': { border: '1px solid ButtonText' }
        }),
        ...(ownerState.color === 'inherit' &&
          ownerState.variant === 'outlined' && {
            borderColor: c.borderStrong,
            color: c.text,
            '&:hover': { borderColor: c.textMuted, backgroundColor: veil.hover }
          }),
        ...(ownerState.color === 'inherit' &&
          ownerState.variant === 'text' && {
            color: c.textMuted,
            '&:hover': { backgroundColor: veil.hover, color: c.text }
          }),
        // O vermelho do tema escuro é claro: o texto branco do MUI fica em 2,8:1. Texto escuro passa de 6:1, e o hover
        // clareia em vez de escurecer para não perder esse contraste.
        ...(ownerState.color === 'error' &&
          ownerState.variant === 'contained' && {
            color: c.background,
            '&:hover': { backgroundColor: lighten(c.error, 0.15) }
          })
      })
    }
  },
  // O TextField/Autocomplete do ui-kit usa OutlinedInput: a notchedOutline já é o foco.
  // Sem isto, o outline global do input competia com a borda do campo (anel duplo).
  MuiOutlinedInput: {
    styleOverrides: {
      input: {
        '&:focus, &:focus-visible': { outline: 'none' }
      },
      root: {
        '&.Mui-focused .MuiOutlinedInput-notchedOutline': {
          borderColor: 'var(--color-focus)'
        }
      }
    }
  },
  MuiPaper: { styleOverrides: { root: { backgroundImage: 'none' } } },
  MuiDialog: { styleOverrides: { paper: overlaySurface } },
  MuiPopover: { styleOverrides: { paper: overlaySurface } },
  MuiTooltip: {
    styleOverrides: {
      tooltip: {
        ...overlaySurface,
        padding: '4px 8px',
        border: `1px solid ${c.line}`,
        color: c.text,
        fontSize: '0.75rem',
        fontWeight: 500
      }
    }
  }
};
