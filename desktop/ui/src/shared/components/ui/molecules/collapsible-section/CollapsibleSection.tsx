import { CountBadge, Disclosure } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import styles from './CollapsibleSection.module.scss';

export interface CollapsibleSectionProps {
  title: string;
  /** Quantos itens a seção guarda; aparece ao lado do título para a pessoa decidir se vale abrir. */
  count?: number;
  /** O que a contagem conta, para o leitor de tela ("3 arquivos ignorados"). */
  countLabel?: string;
  /** Uma frase de contexto, à direita do título. */
  hint?: ReactNode;
  tone?: 'neutral' | 'warning';
  defaultOpen?: boolean;
  children: ReactNode;
}

/** Um grupo de detalhes que começa fechado: o resumo diz o que há e quanto, e o conteúdo técnico só aparece a pedido. */
export function CollapsibleSection({
  title,
  count,
  countLabel,
  hint,
  tone = 'neutral',
  defaultOpen,
  children
}: CollapsibleSectionProps) {
  return (
    <Disclosure
      defaultOpen={defaultOpen}
      summary={
        <span className={styles.summary}>
          <span className={styles.title}>{title}</span>
          {count === undefined ? null : <CountBadge count={count} label={countLabel} tone={tone} />}
          {hint ? <span className={styles.hint}>{hint}</span> : null}
        </span>
      }
    >
      <div className={styles.body}>{children}</div>
    </Disclosure>
  );
}
