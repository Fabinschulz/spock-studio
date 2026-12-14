import { cn } from '@/shared/utils';
import type { Tone } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import styles from './StageTimeline.module.scss';

export interface TimelineStage {
  id: string;
  label: string;
  /** O estado da etapa, normalmente um `StatusLabel`. */
  status?: ReactNode;
  /** Pinta o filete da etapa; o texto do estado continua dizendo o mesmo, a cor só ajuda a varrer a linha. */
  tone?: Tone;
}

export interface StageTimelineProps {
  'aria-label': string;
  stages: readonly TimelineStage[];
  /** Destaca a etapa atual no pipeline (borda e fundo suaves), sem inventar estado. */
  currentId?: string | null;
}

/**
 * As etapas de um processo em sequência, numeradas e com o estado de cada uma. Cada etapa leva um filete no topo e um
 * conector até a seguinte; o que cada etapa faz fica em quem usa o componente, em detalhe expansível.
 */
export function StageTimeline({ 'aria-label': label, stages, currentId = null }: StageTimelineProps) {
  return (
    <ol className={styles.timeline} aria-label={label}>
      {stages.map((stage, index) => {
        const current = currentId != null && stage.id === currentId;
        return (
          <li
            key={stage.id}
            className={cn(styles.stage, stage.tone && styles[stage.tone], current && styles.current)}
            aria-current={current ? 'step' : undefined}
          >
            <span className={styles.title}>
              <span className={styles.index} aria-hidden="true">
                {index + 1}
              </span>
              {stage.label}
            </span>
            {stage.status}
          </li>
        );
      })}
    </ol>
  );
}
