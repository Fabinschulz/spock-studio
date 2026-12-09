import { cn } from '@/shared/utils';
import type { CSSProperties } from 'react';

import styles from './Skeleton.module.scss';

export interface SkeletonProps {
  width?: CSSProperties['width'];
  height?: CSSProperties['height'];
  className?: string;
  /** Atraso do shimmer, em décimos de segundo (0–9), para o esqueleto “respirar” em sequência. */
  delay?: number;
}

/** Um bloco do esqueleto: decorativo, quem o usa diz em texto o que está carregando. */
export function Skeleton({ width = '100%', height = '0.875rem', className, delay = 0 }: SkeletonProps) {
  return (
    <span
      className={cn(styles.bone, className)}
      style={{ width, height, animationDelay: delay > 0 ? `${delay * 0.08}s` : undefined }}
      aria-hidden="true"
    />
  );
}

export interface SkeletonListProps {
  /** O que está carregando, lido pelo leitor de tela. */
  label: string;
  rows?: number;
  /** Uma faixa de indicadores acima das linhas. */
  metrics?: number;
  className?: string;
}

/** O formato do conteúdo enquanto ele não chega: a tela não salta quando ele aparece. */
export function SkeletonList({ label, rows = 6, metrics = 0, className }: SkeletonListProps) {
  return (
    <div className={cn(styles.list, className)} role="status">
      <span className="visually-hidden">{label}</span>
      {metrics > 0 ? (
        <div className={styles.metrics}>
          {Array.from({ length: metrics }, (_, index) => (
            <div key={index} className={styles.metric}>
              <Skeleton width="45%" height="0.75rem" delay={index} />
              <Skeleton width="30%" height="1.5rem" delay={index + 1} />
            </div>
          ))}
        </div>
      ) : null}
      {Array.from({ length: rows }, (_, index) => (
        <div key={index} className={styles.row}>
          <Skeleton width="4.5rem" height="1.25rem" delay={index} />
          <Skeleton width={`${55 - (index % 3) * 10}%`} delay={index + 1} />
          <Skeleton width="20%" delay={index + 2} />
        </div>
      ))}
    </div>
  );
}

export interface SkeletonCardsProps {
  /** O que está carregando, lido pelo leitor de tela. */
  label: string;
  cards?: number;
  className?: string;
}

/** Grade de cartões enquanto o catálogo ou a lista de conexões não chega. */
export function SkeletonCards({ label, cards = 6, className }: SkeletonCardsProps) {
  return (
    <div className={cn(styles.cards, className)} role="status">
      <span className="visually-hidden">{label}</span>
      {Array.from({ length: cards }, (_, index) => (
        <div key={index} className={styles.card}>
          <div className={styles.cardHead}>
            <Skeleton width="2rem" height="2rem" className={styles.avatar} delay={index} />
            <div className={styles.cardTitles}>
              <Skeleton width="55%" height="0.9rem" delay={index + 1} />
              <Skeleton width="35%" height="0.7rem" delay={index + 2} />
            </div>
          </div>
          <Skeleton width="90%" delay={index + 3} />
          <Skeleton width="70%" delay={index + 4} />
        </div>
      ))}
    </div>
  );
}
