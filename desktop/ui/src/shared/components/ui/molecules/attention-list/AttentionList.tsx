import { StatusLabel } from '../../atoms/status-label';
import { cn } from '@/shared/utils';
import type { Tone } from '@mariliz/ui-kit';
import { useId, type ReactNode } from 'react';

import styles from './AttentionList.module.scss';

export interface AttentionItem {
  id: string;
  tone: Extract<Tone, 'info' | 'warning' | 'danger'>;
  /** A causa em uma frase. */
  text: ReactNode;
  /** O único botão que resolve o item, quando há um. */
  action?: ReactNode;
}

export interface AttentionListProps {
  items: readonly AttentionItem[];
  /** Título da lista; o número de itens vai junto. */
  title?: string;
  /** O que dizer quando não há nada; sem ele, a lista vazia some. */
  emptyText?: string;
  className?: string;
}

const TONE_TEXT: Record<AttentionItem['tone'], string> = {
  info: 'Aviso',
  warning: 'Atenção',
  danger: 'Impede'
};

/**
 * Tudo o que pede atenção num lugar só, com a gravidade, a causa e o botão que resolve. Quem junta os avisos de várias fontes
 * decide a ordem (o mais grave primeiro); resolvido o item, ele sai da lista.
 */
export function AttentionList({ items, title = 'Atenção', emptyText, className }: AttentionListProps) {
  const titleId = useId();
  if (items.length === 0 && !emptyText) return null;

  return (
    <section className={cn(styles.root, className)} aria-labelledby={titleId}>
      <h3 id={titleId} className={styles.title}>
        {items.length > 0 ? `${title} (${items.length})` : title}
      </h3>
      {items.length === 0 ? (
        <p className={styles.empty}>{emptyText}</p>
      ) : (
        <ul className={styles.list}>
          {items.map((item) => (
            <li key={item.id} className={styles.item} data-testid={`attention-${item.id}`}>
              <StatusLabel tone={item.tone}>{TONE_TEXT[item.tone]}</StatusLabel>
              <span className={styles.text}>{item.text}</span>
              {item.action ? <span className={styles.action}>{item.action}</span> : null}
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
