import { cn } from '@/shared/utils';
import type { HTMLAttributes } from 'react';

import styles from './ThinkingIndicator.module.scss';

export type ThinkingPhase = 'queued' | 'thinking' | 'working' | 'waiting' | 'streaming';

const PHASE_LABEL: Record<ThinkingPhase, string> = {
  queued: 'Na fila',
  thinking: 'Pensando',
  working: 'Trabalhando',
  waiting: 'Aguardando você',
  streaming: 'Escrevendo'
};

export interface ThinkingIndicatorProps extends HTMLAttributes<HTMLSpanElement> {
  /** Rótulo curto e honesto; se omitido, usa o da fase. */
  label?: string;
  phase?: ThinkingPhase;
  /** Compacto para barra de status / mobile-like footer. */
  density?: 'default' | 'compact';
}

/**
 * Presença viva do agente: não é spinner de fetch.
 * Sinaliza que o modelo/motor está no meio de um ciclo (pensar, ferramenta, espera).
 */
export function ThinkingIndicator({
  label,
  phase = 'thinking',
  density = 'default',
  className,
  ...rest
}: ThinkingIndicatorProps) {
  const text = label ?? PHASE_LABEL[phase];
  return (
    <span
      className={cn(styles.root, density === 'compact' && styles.compact, className)}
      role="status"
      aria-live="polite"
      data-phase={phase}
      {...rest}
    >
      <span className={styles.orb} aria-hidden="true" />
      <span className={styles.label}>{text}</span>
      <span className={styles.dots} aria-hidden="true">
        <span />
        <span />
        <span />
      </span>
    </span>
  );
}
