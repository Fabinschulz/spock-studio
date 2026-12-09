import type { ReactNode } from 'react';

import styles from './StepList.module.scss';

export interface StepListItem {
  id: string;
  title: ReactNode;
  description?: ReactNode;
  /** O que a etapa pede para fazer ali mesmo (copiar um pedido, ler de novo). */
  content?: ReactNode;
}

export interface StepListProps {
  'aria-label': string;
  steps: readonly StepListItem[];
}

/**
 * Um roteiro de poucas etapas para a pessoa seguir, de cima para baixo: o número e o fio entre eles dizem a ordem, e cada
 * etapa traz o que fazer e, quando há, a ação dela. Para o estado de um processo que já roda, use `StageTimeline`.
 */
export function StepList({ 'aria-label': label, steps }: StepListProps) {
  return (
    <ol className={styles.list} aria-label={label}>
      {steps.map((step, index) => (
        <li key={step.id} className={styles.step}>
          <span className={styles.marker} aria-hidden="true">
            {index + 1}
          </span>
          <div className={styles.body}>
            <p className={styles.title}>{step.title}</p>
            {step.description ? <div className={styles.description}>{step.description}</div> : null}
            {step.content ? <div className={styles.content}>{step.content}</div> : null}
          </div>
        </li>
      ))}
    </ol>
  );
}
