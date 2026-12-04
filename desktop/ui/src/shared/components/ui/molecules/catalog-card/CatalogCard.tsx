import { cn } from '@/shared/utils';
import type { ReactNode } from 'react';

import { SurfaceCard } from '../surface-card';
import styles from './CatalogCard.module.scss';

export interface CatalogCardProps {
  icon?: ReactNode;
  title: ReactNode;
  description?: ReactNode;
  badge?: ReactNode;
  /** CTA fora da área de seleção; evita controle aninhado. */
  action?: ReactNode;
  children?: ReactNode;
  selected?: boolean;
  onSelect?: () => void;
  className?: string;
  'aria-expanded'?: boolean;
  'aria-controls'?: string;
  buttonRef?: (element: HTMLElement | null) => void;
}

/**
 * Card de catálogo: ícone, título, descrição curta e CTA.
 * Seleção e ação são irmãos para manter HTML e foco válidos.
 */
export function CatalogCard({
  icon,
  title,
  description,
  badge,
  action,
  children,
  selected = false,
  onSelect,
  className,
  'aria-expanded': ariaExpanded,
  'aria-controls': ariaControls,
  buttonRef
}: CatalogCardProps) {
  const head = (
    <div className={styles.head}>
      {icon ? (
        <span className={styles.icon} aria-hidden="true">
          {icon}
        </span>
      ) : null}
      <div className={styles.titles}>
        <div className={styles.titleRow}>
          <span className={styles.title}>{title}</span>
          {badge}
        </div>
        {description ? <p className={styles.description}>{description}</p> : null}
      </div>
    </div>
  );

  if (!onSelect) {
    return (
      <SurfaceCard className={cn(styles.static, className)} aria-label={typeof title === 'string' ? title : undefined}>
        {head}
        {children}
        {action ? <div className={styles.footer}>{action}</div> : null}
      </SurfaceCard>
    );
  }

  return (
    <li className={cn(styles.item, selected && styles.selected, className)}>
      {/* O nome vem do texto visível (título, selo e descrição): WCAG 2.5.3 pede que o nome contenha o que se lê no botão. */}
      <button
        ref={buttonRef}
        type="button"
        className={styles.select}
        aria-expanded={ariaExpanded}
        aria-controls={ariaControls}
        onClick={onSelect}
      >
        {head}
        {children}
      </button>
      {action ? <div className={styles.footer}>{action}</div> : null}
    </li>
  );
}
