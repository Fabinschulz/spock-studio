import { cn } from '@/shared/utils';
import type { Tone } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import styles from './CatalogCard.module.scss';

export interface CatalogCardProps {
  /** Normalmente um `ProviderLogo`; o item reserva a área à esquerda para ele. */
  icon?: ReactNode;
  /**
   * Tinta do ícone genérico (categoria, tipo). Logos de provedor já trazem a própria cor: deixe neutro.
   */
  iconTone?: Tone;
  title: ReactNode;
  description?: ReactNode;
  /** O estado do item, à direita do texto. */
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
 * Item de catálogo em linha: ícone ou marca à esquerda, nome e descrição curta no centro, estado e ação à direita. Em
 * espaço estreito a ação desce para baixo do texto. Seleção e ação são irmãs para manter HTML e foco válidos.
 */
export function CatalogCard({
  icon,
  iconTone = 'neutral',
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
  const body = (
    <>
      <div className={styles.head}>
        {icon ? (
          <span
            className={cn(
              styles.icon,
              iconTone !== 'neutral' && styles.tinted,
              iconTone !== 'neutral' && styles[`tone_${iconTone}`]
            )}
            aria-hidden="true"
          >
            {icon}
          </span>
        ) : null}
        <div className={styles.titles}>
          <span className={styles.title}>{title}</span>
          {description ? <p className={styles.description}>{description}</p> : null}
        </div>
        {badge ? <span className={styles.badge}>{badge}</span> : null}
      </div>
      {children}
    </>
  );

  if (!onSelect) {
    return (
      <article className={cn(styles.row, className)} aria-label={typeof title === 'string' ? title : undefined}>
        <div className={styles.body}>{body}</div>
        {action ? <div className={styles.footer}>{action}</div> : null}
      </article>
    );
  }

  return (
    <li className={cn(styles.row, styles.item, selected && styles.selected, className)}>
      {/* O nome vem do texto visível (título, selo e descrição): WCAG 2.5.3 pede que o nome contenha o que se lê no botão. */}
      <button
        ref={buttonRef}
        type="button"
        className={cn(styles.body, styles.select)}
        aria-expanded={ariaExpanded}
        aria-controls={ariaControls}
        onClick={onSelect}
      >
        {body}
      </button>
      {action ? <div className={styles.footer}>{action}</div> : null}
    </li>
  );
}
