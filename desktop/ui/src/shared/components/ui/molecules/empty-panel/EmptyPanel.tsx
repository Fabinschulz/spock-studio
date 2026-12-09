import { cn } from '@/shared/utils';
import type { ReactNode } from 'react';

import styles from './EmptyPanel.module.scss';

export interface EmptyPanelProps {
  /** Um ícone do conjunto da marca; decorativo, o título diz o mesmo. */
  icon: ReactNode;
  /** O que falta, em uma linha. É texto, não título de seção, para não furar a ordem dos títulos da página. */
  title: string;
  /** O que está acontecendo e por quê. */
  children: ReactNode;
  /** Os passos para resolver, em ordem; vira uma lista numerada. */
  steps?: readonly ReactNode[];
  /** O próximo passo: uma ação principal e, se couber, um caminho alternativo. */
  actions?: ReactNode;
  /** Numa linha só (ícone à esquerda), para o vazio que não pode ocupar a tela. */
  compact?: boolean;
  className?: string;
}

/** O estado vazio com ícone, explicação e saída: a pessoa vê o que está vazio, por quê e o que fazer a seguir. */
export function EmptyPanel({ icon, title, children, steps, actions, compact = false, className }: EmptyPanelProps) {
  return (
    <div className={cn(styles.panel, compact && styles.compact, className)}>
      <span className={styles.icon} aria-hidden="true">
        {icon}
      </span>
      <div className={styles.body}>
        <p className={styles.title}>{title}</p>
        <div className={styles.text}>{children}</div>
        {steps && steps.length > 0 ? (
          <ol className={styles.steps}>
            {steps.map((step, index) => (
              <li key={index}>{step}</li>
            ))}
          </ol>
        ) : null}
        {actions ? <div className={styles.actions}>{actions}</div> : null}
      </div>
    </div>
  );
}
