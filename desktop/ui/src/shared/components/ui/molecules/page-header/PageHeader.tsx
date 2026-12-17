import { cn } from '@/shared/utils';
import type { ReactNode } from 'react';
import { Disclosure } from '@mariliz/ui-kit';
import styles from './PageHeader.module.scss';
import { ParentsNav, TrailNav } from './trail-nav';

export interface Crumb {
  label: string;
  to?: string;
}

interface PageHeaderProps {
  title: ReactNode;
  /** Contagem ou estado curto ao lado do título (ex.: "63 disponíveis"). */
  meta?: ReactNode;
  description?: ReactNode;
  details?: ReactNode;
  breadcrumb?: readonly Crumb[];
  actions?: ReactNode;
  /** Título no tamanho de seção e espaços menores: para telas de trabalho, onde o conteúdo é o protagonista. */
  compact?: boolean;
}

export function PageHeader({
  title,
  meta,
  description,
  details,
  breadcrumb,
  actions,
  compact = false
}: PageHeaderProps) {
  return (
    <header className={cn(styles.header, compact && styles.compact)}>
      {compact ? <ParentsNav parents={breadcrumb ?? []} /> : <TrailNav trail={breadcrumb ?? []} />}
      <div className={styles.row}>
        <div className={styles.heading}>
          <h1 className={styles.title}>{title}</h1>
          {meta ? <p className={styles.meta}>{meta}</p> : null}
        </div>
        {actions ? <div className={styles.actions}>{actions}</div> : null}
      </div>
      {description ? <p className={styles.description}>{description}</p> : null}
      {details ? <Disclosure summary="Como funciona">{details}</Disclosure> : null}
    </header>
  );
}
