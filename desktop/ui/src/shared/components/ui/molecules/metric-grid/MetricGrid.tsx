import { cn } from '@/shared/utils';
import { Tooltip } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import styles from './MetricGrid.module.scss';

export interface MetricGridProps {
  'aria-label': string;
  children: ReactNode;
  /** `compact` é a faixa de resumo acima de uma lista: menos altura, o mesmo alinhamento. */
  density?: 'comfortable' | 'compact';
  className?: string;
}

/** Indicadores lado a lado, separados por filetes numa só superfície: lê-se como um painel, não como quatro cartões. */
export function MetricGrid({ children, density = 'comfortable', className, ...rest }: MetricGridProps) {
  return (
    <ul className={cn(styles.grid, density === 'compact' && styles.compact, className)} {...rest}>
      {children}
    </ul>
  );
}

export interface MetricItemProps {
  label: string;
  value: ReactNode;
  /** Uma linha curta de contexto; a explicação longa não cabe aqui. */
  hint?: ReactNode;
  /** `warning` e `danger` pintam o valor, para o número que pede atenção se destacar dos demais. */
  tone?: 'neutral' | 'success' | 'warning' | 'danger' | 'info';
  /** Ícone ao lado do rótulo. Decorativo. */
  icon?: ReactNode;
  /** Tinta do ícone; por omissão segue `tone`. Use para dar cor sem pintar o número. */
  iconTone?: 'neutral' | 'success' | 'warning' | 'danger' | 'info';
  /**
   * O número vira filtro: clicar mostra só o que ele conta. O estado vai em `selected` (`aria-pressed`), e `actionLabel`
   * diz o que o clique faz, para o leitor de tela.
   */
  onSelect?: () => void;
  selected?: boolean;
  actionLabel?: string;
  /** O que o número mede, na dica ao passar o mouse ou focar. Só vale num item com `onSelect`, o único que recebe foco. */
  help?: string;
}

export function MetricItem({
  label,
  value,
  hint,
  tone = 'neutral',
  icon,
  iconTone,
  onSelect,
  selected,
  actionLabel,
  help
}: MetricItemProps) {
  const resolvedIconTone = iconTone ?? tone;
  const content = (
    <>
      <span className={styles.label}>
        {icon ? (
          <span
            className={cn(styles.icon, resolvedIconTone !== 'neutral' && styles[resolvedIconTone])}
            aria-hidden="true"
          >
            {icon}
          </span>
        ) : null}
        {label}
      </span>
      <span className={cn(styles.value, tone !== 'neutral' && styles[tone])}>{value}</span>
      {hint ? <span className={styles.hint}>{hint}</span> : null}
    </>
  );
  return (
    <li className={cn(styles.item, onSelect && styles.interactive, selected && styles.selected)}>
      {onSelect ? (
        <Tooltip title={help ?? ''} disabled={!help}>
          <button
            type="button"
            className={styles.button}
            aria-pressed={selected ?? false}
            aria-label={actionLabel}
            title={help ? undefined : actionLabel}
            onClick={onSelect}
          >
            {content}
          </button>
        </Tooltip>
      ) : (
        content
      )}
    </li>
  );
}
