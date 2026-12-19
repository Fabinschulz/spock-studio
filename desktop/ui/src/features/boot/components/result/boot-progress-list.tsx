import { LoadingState } from '@/shared/components';
import { arriveIn, changeIn, markIn, useArrivals, useChangeMotion } from '@/shared/motion';
import { useRef } from 'react';

import { progressLabel, type BootProgress, type ProgressStepStatus } from '../../domain/boot-progress';
import styles from './boot-progress-list.module.scss';

const STATUS_LABEL: Record<ProgressStepStatus, string> = {
  pending: 'aguardando',
  running: 'em andamento',
  completed: 'feito',
  skipped: 'não se aplica',
  failed: 'não deu certo',
  blocked: 'bloqueado'
};

interface BootProgressListProps {
  /** A frase de quando o pedido começou; vale até o motor dizer em que fase está. */
  label: string;
  progress: BootProgress;
}

/**
 * O que o Spock está fazendo agora e os passos do plano, como o motor confirmou. Nada aqui é estimado: sem evento do motor
 * ainda, só aparece a frase do início, e um passo só muda quando o motor diz que mudou.
 */
export function BootProgressList({ label, progress }: BootProgressListProps) {
  const text = progressLabel(progress, label);
  const wrapRef = useRef<HTMLDivElement>(null);
  const stepsRef = useRef<HTMLOListElement>(null);

  // O movimento só acompanha o que o motor confirmou (ver docs/redesign/movimento.md): a fase que mudou reacende o texto, o
  // passo que o motor trouxe entra e a marca do passo que mudou de estado assenta. Sem evento novo, nada se mexe, e nada
  // aqui repete para sempre.
  useChangeMotion(wrapRef, text, () => {
    changeIn(wrapRef.current?.firstElementChild ?? null);
  });
  useArrivals(
    stepsRef,
    '[data-step]',
    progress.steps.map((step) => step.id),
    (arrived) => {
      arriveIn(arrived);
    }
  );
  useArrivals(
    stepsRef,
    '[data-mark]',
    progress.steps.map((step) => `${step.id}:${step.status}`),
    (marks) => {
      // Um passo que só chegou aguardando não mudou de estado: a entrada dele já diz tudo.
      const changed = marks.filter((mark) => mark.closest<HTMLElement>('[data-step]')?.dataset.status !== 'pending');
      markIn(changed);
      changeIn(changed.map((mark) => mark.parentElement?.querySelector('[data-state]')).filter(Boolean) as Element[]);
    }
  );

  return (
    <div className={styles.wrap} ref={wrapRef}>
      <LoadingState>{text}</LoadingState>
      {progress.steps.length > 0 ? (
        <ol className={styles.steps} aria-label="Andamento do pedido" ref={stepsRef}>
          {progress.steps.map((step) => (
            <li key={step.id} className={styles.step} data-step data-motion-key={step.id} data-status={step.status}>
              <span
                className={styles.mark}
                aria-hidden="true"
                data-mark
                data-motion-key={`${step.id}:${step.status}`}
              />
              <span className={styles.title}>{step.title}</span>
              <span className={styles.state} data-state>
                {STATUS_LABEL[step.status]}
              </span>
            </li>
          ))}
        </ol>
      ) : null}
    </div>
  );
}
