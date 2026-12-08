import { cn } from '@/shared/utils';
import type { ReactNode } from 'react';

import styles from './FilterToolbar.module.scss';

export interface FilterToolbarProps {
  search?: ReactNode;
  children?: ReactNode;
  /** `inline` põe a busca e os filtros na mesma linha quando há largura; sem ela, um grupo desce para a linha de baixo. */
  layout?: 'stacked' | 'inline';
  className?: string;
}

/** Busca + fileiras de filtros; a página só monta os chips. */
export function FilterToolbar({ search, children, layout = 'stacked', className }: FilterToolbarProps) {
  return (
    <div className={cn(styles.toolbar, layout === 'inline' && styles.inline, className)}>
      {search}
      {children ? <div className={styles.rows}>{children}</div> : null}
    </div>
  );
}

export interface FilterChipRowProps {
  'aria-label': string;
  children: ReactNode;
  className?: string;
}

export function FilterChipRow({ children, className, ...rest }: FilterChipRowProps) {
  return (
    <div className={cn(styles.chips, className)} role="group" {...rest}>
      {children}
    </div>
  );
}
