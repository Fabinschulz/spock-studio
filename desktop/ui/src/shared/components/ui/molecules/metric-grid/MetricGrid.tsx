import { cn } from '@/shared/utils';
import type { ReactNode } from 'react';

import styles from './MetricGrid.module.scss';

export interface MetricGridProps {
  'aria-label': string;
  children: ReactNode;
  className?: string;
}

/** Indicadores lado a lado, separados por filetes numa só superfície: lê-se como um painel, não como quatro cartões. */
export function MetricGrid({ children, className, ...rest }: MetricGridProps) {
  return (
    <ul className={cn(styles.grid, className)} {...rest}>
      {children}
    </ul>
  );
}

export interface MetricItemProps {
  label: string;
  value: ReactNode;
  /** Uma linha curta de contexto; a explicação longa não cabe aqui. */
  hint?: ReactNode;
  /** `warning` e `danger` pintam o valor, para o número que pede atenção se destacar dos demais. */
  tone?: 'neutral' | 'warning' | 'danger';
}

export function MetricItem({ label, value, hint, tone = 'neutral' }: MetricItemProps) {
  return (
    <li className={styles.item}>
      <p className={styles.label}>{label}</p>
      <p className={cn(styles.value, tone !== 'neutral' && styles[tone])}>{value}</p>
      {hint ? <p className={styles.hint}>{hint}</p> : null}
    </li>
  );
}
