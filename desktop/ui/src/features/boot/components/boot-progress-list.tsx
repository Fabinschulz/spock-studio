import { LoadingState } from '@/shared/components';

import { progressLabel, type BootProgress, type ProgressStepStatus } from '../domain/boot-progress';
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
  return (
    <div className={styles.wrap}>
      <LoadingState>{progressLabel(progress, label)}</LoadingState>
      {progress.steps.length > 0 ? (
        <ol className={styles.steps} aria-label="Andamento do pedido">
          {progress.steps.map((step) => (
            <li key={step.id} className={styles.step} data-status={step.status}>
              <span className={styles.mark} aria-hidden="true" />
              <span className={styles.title}>{step.title}</span>
              <span className={styles.state}>{STATUS_LABEL[step.status]}</span>
            </li>
          ))}
        </ol>
      ) : null}
    </div>
  );
}
