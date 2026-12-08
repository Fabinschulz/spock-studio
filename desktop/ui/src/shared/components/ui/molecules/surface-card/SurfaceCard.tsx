import { cn } from '@/shared/utils';
import type { HTMLAttributes, ReactNode } from 'react';

import styles from './SurfaceCard.module.scss';

export interface SurfaceCardProps extends HTMLAttributes<HTMLElement> {
  children: ReactNode;
  /**
   * `quiet` (padrão) = superfície neutra com borda do tema, para agrupar sem disputar a atenção; `flush` = só borda sobre o
   * fundo da página; `raised` = a assinatura da marca (filete e véu teal), só para o que precisa mesmo de destaque.
   */
  tone?: 'raised' | 'flush' | 'quiet';
  as?: 'article' | 'section' | 'div';
}

/** Superfície com borda e raio do tema: base de cards de catálogo e configuração. */
export function SurfaceCard({ children, tone = 'quiet', as: Tag = 'article', className, ...rest }: SurfaceCardProps) {
  return (
    <Tag className={cn(styles.card, tone !== 'raised' && styles[tone], className)} {...rest}>
      {children}
    </Tag>
  );
}
