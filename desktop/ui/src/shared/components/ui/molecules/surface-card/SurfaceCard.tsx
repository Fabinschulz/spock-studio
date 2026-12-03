import { cn } from '@/shared/utils';
import type { HTMLAttributes, ReactNode } from 'react';

import styles from './SurfaceCard.module.scss';

export interface SurfaceCardProps extends HTMLAttributes<HTMLElement> {
  children: ReactNode;
  /** `raised` = superfície; `flush` = só borda sobre o fundo da página. */
  tone?: 'raised' | 'flush';
  as?: 'article' | 'section' | 'div';
}

/** Superfície com borda e raio do tema — base de cards de catálogo e configuração. */
export function SurfaceCard({
  children,
  tone = 'raised',
  as: Tag = 'article',
  className,
  ...rest
}: SurfaceCardProps) {
  return (
    <Tag className={cn(styles.card, tone === 'flush' && styles.flush, className)} {...rest}>
      {children}
    </Tag>
  );
}
