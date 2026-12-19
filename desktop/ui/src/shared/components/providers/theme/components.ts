import type { ThemeOptions } from '@mui/material/styles';

import { overlay } from './brand-palette';
import { RouterLinkBehavior } from './router-link';

const overlaySurface = {
  backgroundColor: 'var(--color-overlay)',
  backdropFilter: overlay.backdrop,
  '@media (prefers-reduced-transparency: reduce)': {
    backgroundColor: 'var(--color-surface-raised)',
    backdropFilter: 'none'
  }
};

// Fonte de verdade: --control-height e --control-height-sm em _tokens.scss.
export const CONTROL_HEIGHT = { small: 28, medium: 34 } as const;

/** Medidas do interruptor pequeno, em px: o trilho, a bolinha desligada (menor) e a ligada (maior), e a folga de cada uma. */
const SWITCH = { width: 38, height: 22, offThumb: 12, onThumb: 16, offOffset: 5, onOffset: 3 } as const;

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
    // Com o indicador no início, o rótulo continua visível e lido enquanto a ação roda. Todo botão é pequeno: um tamanho só
    // deixa a interface num ritmo; quem precisar de outro diz `size` e explica no código.
    defaultProps: { disableElevation: true, loadingPosition: 'start', size: 'small' },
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
          borderColor: 'var(--color-border-strong)',
          color: 'var(--color-text)',
          '&:hover': { borderColor: 'var(--color-text-muted)', backgroundColor: 'var(--veil-hover)' },
          '&:active': { backgroundColor: 'var(--veil-selected)' }
        }),
        ...(ownerState.color === 'inherit' &&
          ownerState.variant === 'text' && {
            color: 'var(--color-text-muted)',
            '&:hover': { backgroundColor: 'var(--veil-hover)', color: 'var(--color-text)' },
            '&:active': { backgroundColor: 'var(--veil-selected)' }
          }),
        ...(ownerState.variant === 'outlined' &&
          ownerState.color === 'error' && {
            borderColor: 'var(--color-error)',
            color: 'var(--color-error)',
            '&:hover': { borderColor: 'var(--color-error-hover)', backgroundColor: 'var(--tone-danger-bg)' }
          }),
        // O vermelho do tema escuro é claro: o texto branco do MUI fica em 2,8:1. O texto sobre o perigo segue o token
        // do tema (escuro no carvão, claro no tema claro) para passar de 4,5:1.
        ...(ownerState.color === 'error' &&
          ownerState.variant === 'contained' && {
            color: 'var(--color-on-danger)',
            '&:hover': { backgroundColor: 'var(--color-error-hover)' }
          }),
        '&.Mui-disabled': {
          ...(ownerState.variant === 'outlined' && { borderColor: 'var(--veil-disabled-fill)' })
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
  // O interruptor segue o botão: pequeno em todo lugar, sem cada tela repetir `size`. O do kit tem 52x32 fixos e nenhuma
  // variante pequena: esta refaz a geometria dele (trilho, bolinha e deslocamento) em 38x22, a mesma proporção.
  MuiSwitch: {
    defaultProps: { size: 'small' },
    styleOverrides: {
      sizeSmall: {
        width: SWITCH.width,
        height: SWITCH.height,
        '& .MuiSwitch-switchBase': {
          marginTop: SWITCH.offOffset,
          marginLeft: SWITCH.offOffset,
          '&.Mui-checked': {
            transform: `translateX(${SWITCH.width - SWITCH.onThumb - SWITCH.onOffset * 2}px)`,
            marginTop: SWITCH.onOffset,
            marginLeft: SWITCH.onOffset,
            '& .MuiSwitch-thumb': { width: SWITCH.onThumb, height: SWITCH.onThumb }
          }
        },
        '& .MuiSwitch-thumb': { width: SWITCH.offThumb, height: SWITCH.offThumb },
        '& .MuiSwitch-track': { borderRadius: SWITCH.height / 2 }
      }
    }
  },
  // O TextField do kit põe o texto de ajuda em 16px e na cor da marca, maior que o rótulo do próprio campo, e o faz dentro
  // dele (`& .MuiFormHelperText-root`): o `&&` ganha na especificidade. Aqui a ajuda é apoio, não destaque.
  MuiTextField: {
    styleOverrides: {
      root: {
        '&& .MuiFormHelperText-root': {
          margin: '4px 0 0',
          fontSize: 'var(--font-size-xs)',
          lineHeight: 'var(--line-height-caption)',
          '&:not(.Mui-error)': { color: 'var(--color-text-muted)' }
        }
      }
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
        border: '1px solid var(--color-border)',
        color: 'var(--color-text)',
        fontSize: '0.75rem',
        fontWeight: 500
      }
    }
  }
};
