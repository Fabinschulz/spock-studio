import { cn } from '@/shared/utils';
import type { ElementType, ReactNode } from 'react';
import styles from './Container.module.scss';

interface ContainerProps {
  as?: ElementType;
  className?: string;
  /** `page` (padrão) dá margem e deixa a página rolar; `fill` entrega a área inteira, para telas que dividem o espaço em regiões. */
  variant?: 'page' | 'fill';
  children: ReactNode;
}

export function Container({ as: Tag = 'div', className, variant = 'page', children }: ContainerProps) {
  return <Tag className={cn(styles.container, variant === 'fill' && styles.fill, className)}>{children}</Tag>;
}
