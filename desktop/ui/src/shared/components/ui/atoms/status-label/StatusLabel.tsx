import { cn } from '@/shared/utils';
import type { Tone } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import styles from './StatusLabel.module.scss';

export interface StatusLabelProps {
  tone?: Tone;
  children: ReactNode;
  className?: string;
}

/**
 * O estado em texto com um ponto de cor, sem a pílula do `StatusChip`: para listas em que o estado acompanha o item e não
 * deve competir com ele. A cor reforça o texto, nunca o substitui.
 */
export function StatusLabel({ tone = 'neutral', children, className }: StatusLabelProps) {
  return (
    <span className={cn(styles.label, styles[tone], className)}>
      <span className={styles.dot} aria-hidden="true" />
      {children}
    </span>
  );
}
