import { cn } from '@/shared/utils';
import type { KeyboardEvent, PointerEvent } from 'react';

import styles from './Splitter.module.scss';

interface SplitterProps {
  /** A direção da barra: `horizontal` ajusta a altura de um painel de baixo; `vertical`, a largura de um da direita. */
  orientation: 'horizontal' | 'vertical';
  label: string;
  size: number;
  min: number;
  max: number;
  step: number;
  /**
   * Para onde o painel cresce. O padrão (`start`) é o de um painel encostado à direita ou embaixo, que cresce para a
   * esquerda e para cima; `end` serve ao painel encostado à esquerda, que cresce para a direita.
   */
  growsToward?: 'start' | 'end';
  /** Recebe o tamanho pedido; quem guarda o tamanho é quem o limita. */
  onResize: (size: number) => void;
}

const KEYS = {
  start: {
    horizontal: { grow: 'ArrowUp', shrink: 'ArrowDown' },
    vertical: { grow: 'ArrowLeft', shrink: 'ArrowRight' }
  },
  end: {
    horizontal: { grow: 'ArrowDown', shrink: 'ArrowUp' },
    vertical: { grow: 'ArrowRight', shrink: 'ArrowLeft' }
  }
} as const;

// Nem todo arrasto termina em pointerup: o sistema pode cancelar o ponteiro ou a captura pode se perder. Sem ouvir os três, o
// pointermove ficava preso e a alça passava a redimensionar com o ponteiro só passando por cima.
const DRAG_ENDS = ['pointerup', 'pointercancel', 'lostpointercapture'] as const;

/** Arrastar ou usar as setas: quem não usa mouse também ajusta o tamanho. Home e End levam ao mínimo e ao máximo. */
export function Splitter({ orientation, label, size, min, max, step, growsToward = 'start', onResize }: SplitterProps) {
  const position = (event: { clientX: number; clientY: number }) =>
    orientation === 'horizontal' ? event.clientY : event.clientX;

  const onPointerDown = (event: PointerEvent<HTMLDivElement>) => {
    const start = position(event);
    const startSize = size;
    const handle = event.currentTarget;
    handle.setPointerCapture(event.pointerId);
    const direction = growsToward === 'start' ? 1 : -1;
    const move = (moved: globalThis.PointerEvent) => onResize(startSize + direction * (start - position(moved)));
    const stop = () => {
      handle.removeEventListener('pointermove', move);
      for (const end of DRAG_ENDS) handle.removeEventListener(end, stop);
    };
    handle.addEventListener('pointermove', move);
    for (const end of DRAG_ENDS) handle.addEventListener(end, stop);
  };

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    const next: Record<string, number> = {
      [KEYS[growsToward][orientation].grow]: size + step,
      [KEYS[growsToward][orientation].shrink]: size - step,
      Home: min,
      End: max
    };
    if (!(event.key in next)) return;
    event.preventDefault();
    onResize(next[event.key]!);
  };

  /* eslint-disable jsx-a11y/no-noninteractive-element-interactions, jsx-a11y/no-noninteractive-tabindex --
     o padrão "window splitter" do WAI-ARIA é um separator focável que se move pelo teclado; a regra não o conhece. */
  return (
    <div
      role="separator"
      aria-orientation={orientation}
      aria-label={label}
      aria-valuenow={size}
      aria-valuemin={min}
      aria-valuemax={max}
      tabIndex={0}
      className={cn(styles.splitter, styles[orientation], growsToward === 'end' && styles.end)}
      onPointerDown={onPointerDown}
      onKeyDown={onKeyDown}
    />
  );
  /* eslint-enable jsx-a11y/no-noninteractive-element-interactions, jsx-a11y/no-noninteractive-tabindex */
}
