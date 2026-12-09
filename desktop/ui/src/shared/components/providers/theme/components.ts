import { lighten, type ThemeOptions } from '@mui/material/styles';

import { brandPalette as c, overlay, veil } from './brand-palette';
import { RouterLinkBehavior } from './router-link';

const overlaySurface = {
  backgroundColor: overlay.background,
  backdropFilter: overlay.backdrop,
  '@media (prefers-reduced-transparency: reduce)': { backgroundColor: c.raised, backdropFilter: 'none' }
};

// Fonte de verdade: --control-height e --control-height-sm em _tokens.scss.
export const CONTROL_HEIGHT = { small: 28, medium: 34 } as const;

const controlTransition = [
  'background-color var(--duration-fast) var(--ease)',
  'border-color var(--duration-fast) var(--ease)',
  'color var(--duration-fast) var(--ease)'
].join(', ');

type ButtonOwner = { variant?: string; color?: string };

/**
 * Secundária é sempre neutra: a borda na cor da marca fazia um botão de apoio parecer a ação principal. Por isso o
 * `outlined` sem cor (primário) ganha o mesmo visual do `outlined` + `inherit`.
 */
const isNeutralOutlined = ({ variant, color }: ButtonOwner) =>
  variant === 'outlined' && (color === undefined || color === 'inherit' || color === 'primary');

const buttonPadding = (size: 'small' | 'medium', variant: string | undefined) => {
  const inline = variant === 'text' ? 'var(--space-2)' : size === 'small' ? 'var(--space-3)' : 'var(--space-4)';
  return `${size === 'small' ? '4px' : '6px'} ${inline}`;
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
    // Com o indicador no início, o rótulo continua visível e lido enquanto a ação roda.
    defaultProps: { disableElevation: true, loadingPosition: 'start' },
    styleOverrides: {
      root: ({ ownerState }) => ({
        textTransform: 'none',
        minHeight: CONTROL_HEIGHT.medium,
        borderRadius: 'var(--radius-sm)',
        fontWeight: 'var(--font-weight-semibold)',
        transition: controlTransition,
        '& .MuiButton-startIcon': { marginLeft: 0, marginRight: 'var(--control-gap)' },
        '& .MuiButton-endIcon': { marginLeft: 'var(--control-gap)', marginRight: 0 },
        '&.MuiButton-loading': { cursor: 'progress' },
        // No alto contraste do Windows o preenchimento some e o botão principal vira texto solto, sem forma de botão
        // (WCAG 1.4.11): a borda de sistema o mantém reconhecível.
        ...(ownerState.variant === 'contained' && {
          '@media (forced-colors: active)': { border: '1px solid ButtonText' }
        }),
        ...(ownerState.variant === 'contained' &&
          (ownerState.color === undefined || ownerState.color === 'primary') && {
            '&:active': { backgroundColor: 'var(--color-primary-active)' }
          }),
        ...(isNeutralOutlined(ownerState) && {
          borderColor: c.borderStrong,
          color: c.text,
          '&:hover': { borderColor: c.textMuted, backgroundColor: veil.hover },
          '&:active': { backgroundColor: veil.selected }
        }),
        ...(ownerState.color === 'inherit' &&
          ownerState.variant === 'text' && {
            color: c.textMuted,
            '&:hover': { backgroundColor: veil.hover, color: c.text },
            '&:active': { backgroundColor: veil.selected }
          }),
        ...(ownerState.variant === 'outlined' &&
          ownerState.color === 'error' && {
            borderColor: c.error,
            color: c.error,
            '&:hover': { borderColor: lighten(c.error, 0.15), backgroundColor: 'var(--tone-danger-bg)' }
          }),
        // O vermelho do tema escuro é claro: o texto branco do MUI fica em 2,8:1. Texto escuro passa de 6:1, e o hover
        // clareia em vez de escurecer para não perder esse contraste.
        ...(ownerState.color === 'error' &&
          ownerState.variant === 'contained' && {
            color: c.background,
            '&:hover': { backgroundColor: lighten(c.error, 0.15) }
          }),
        '&.Mui-disabled': {
          ...(ownerState.variant === 'outlined' && { borderColor: veil.disabledFill })
        }
      }),
      sizeSmall: ({ ownerState }) => ({
        minHeight: CONTROL_HEIGHT.small,
        padding: buttonPadding('small', ownerState.variant),
        fontSize: 'var(--font-size-xs)',
        lineHeight: '16px',
        '& svg': { fontSize: '14px !important' }
      }),
      sizeMedium: ({ ownerState }) => ({
        padding: buttonPadding('medium', ownerState.variant),
        fontSize: 'var(--font-size-sm)',
        lineHeight: '20px',
        '& svg': { fontSize: '16px !important' }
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
