import { Button } from '@mariliz/ui-kit';

import { stageLabel, stageStateLabel } from '../../domain/labels';
import { nextStep, type AssessmentTab } from '../../domain/stages';
import styles from './stage-rail.module.scss';
import commonStyles from '../common/common.module.scss';

interface StageRailProps {
  stages: { name: string; state: string; reason: string | null }[];
  cancelled: boolean;
  onGo: (tab: AssessmentTab) => void;
}

/**
 * O andamento da avaliação, visível em qualquer aba: as etapas que o motor grava, com o estado dito em texto (nunca só por
 * cor), e o próximo passo com um botão que leva à aba certa. Só lê o que o motor já registrou; não decide nada.
 */
export function StageRail({ stages, cancelled, onGo }: StageRailProps) {
  const next = nextStep(stages, cancelled);
  return (
    <nav className={styles.rail} aria-label="Andamento da avaliação">
      <ol className={styles.railSteps}>
        {stages.map((stage, index) => (
          <li
            key={stage.name}
            className={styles.railStep}
            data-state={stage.state}
            aria-current={next?.stage === stage.name ? 'step' : undefined}
            title={stage.reason ?? undefined}
          >
            <span className={styles.railIndex} aria-hidden="true">
              {index + 1}
            </span>
            <span className={styles.railName}>{stageLabel(stage.name)}</span>
            <span className={styles.railState}>{stageStateLabel(stage.state)}</span>
          </li>
        ))}
      </ol>
      {next ? (
        <div className={styles.railNext}>
          <span>
            <strong>Próximo passo:</strong> {next.text}
          </span>
          <Button type="button" variant="outlined" size="small" onClick={() => onGo(next.tab)}>
            Ir para a etapa
          </Button>
        </div>
      ) : (
        <p className={commonStyles.muted}>Esta avaliação foi cancelada: não há próximo passo.</p>
      )}
    </nav>
  );
}
