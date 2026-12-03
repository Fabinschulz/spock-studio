import { cn } from '@/shared/utils';
import type { ButtonHTMLAttributes, ReactNode } from 'react';

import styles from './FilterChip.module.scss';

export interface FilterChipProps extends Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'children'> {
  label: ReactNode;
  /** Contagem à direita do rótulo; entra no nome acessível como "Rótulo (N)". */
  count?: number;
  selected?: boolean;
}

/** Chip de filtro em cápsula. Ativo = contraste invertido; inativo = contorno. */
export function FilterChip({
  label,
  count,
  selected = false,
  className,
  type = 'button',
  ...rest
}: FilterChipProps) {
  const accessibleName =
    count !== undefined && typeof label === 'string' ? `${label} (${count})` : undefined;

  return (
    <button
      type={type}
      className={cn(styles.chip, selected && styles.selected, className)}
      aria-pressed={selected}
      aria-label={accessibleName}
      {...rest}
    >
      <span className={styles.label}>{label}</span>
      {count !== undefined ? (
        <span className={styles.count} aria-hidden={accessibleName ? true : undefined}>
          {count}
        </span>
      ) : null}
    </button>
  );
}
