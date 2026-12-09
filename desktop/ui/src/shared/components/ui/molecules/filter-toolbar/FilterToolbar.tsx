import { cn } from '@/shared/utils';
import type { ReactNode, Ref } from 'react';

import styles from './FilterToolbar.module.scss';

export interface FilterToolbarProps {
  search?: ReactNode;
  children?: ReactNode;
  /** `inline` põe a busca e os filtros na mesma linha quando há largura; sem ela, um grupo desce para a linha de baixo. */
  layout?: 'stacked' | 'inline';
  /** Fica no topo da área que rola: busca, filtros e contador continuam à mão numa lista longa. */
  sticky?: boolean;
  /** Ordenação e modo de ver, à direita: mudam a forma da lista, não o que entra nela. */
  trailing?: ReactNode;
  /** Quantos itens passam. Anunciado sem tirar o foco de onde a pessoa está. */
  count?: ReactNode;
  /** A linha de baixo: os filtros em vigor (`ActiveFilters`). */
  footer?: ReactNode;
  className?: string;
  /** Quem põe algo fixo logo abaixo da barra mede a altura dela por aqui. */
  ref?: Ref<HTMLDivElement>;
}

/** Busca + fileiras de filtros; a página só monta os chips. */
export function FilterToolbar({
  search,
  children,
  layout = 'stacked',
  sticky = false,
  trailing,
  count,
  footer,
  className,
  ref
}: FilterToolbarProps) {
  const hasStatus = count !== undefined || footer;
  return (
    <div
      ref={ref}
      className={cn(styles.toolbar, layout === 'inline' && styles.inline, sticky && styles.sticky, className)}
    >
      <div className={styles.main}>
        {search}
        {children ? <div className={styles.rows}>{children}</div> : null}
        {trailing ? <div className={styles.trailing}>{trailing}</div> : null}
      </div>
      {hasStatus ? (
        <div className={styles.status}>
          {count !== undefined ? (
            <p className={styles.count} role="status">
              {count}
            </p>
          ) : null}
          {footer}
        </div>
      ) : null}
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
