import { SurfaceCard } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';
import { useId } from 'react';

import type { OverviewNextStep } from '../../domain/next-step';
import styles from '../../project-page.module.scss';

/**
 * Uma sugestão só, com um botão: o resumo diz o que há e o que fazer com isso. Sem o que fazer, diz "Nada pendente". É o
 * único card com a assinatura da marca.
 */
export function OverviewNextStepBanner({ step }: { step: OverviewNextStep }) {
  const titleId = useId();

  return (
    <SurfaceCard as="section" tone="raised" className={styles.nextStep} aria-labelledby={titleId}>
      <div className={styles.nextStepText}>
        <p className={styles.nextStepKicker}>Próximo passo</p>
        <h2 id={titleId} className={styles.nextStepTitle}>
          {step.title}
        </h2>
        <p className={styles.nextStepHint}>{step.text}</p>
      </div>
      {step.action && step.to ? (
        <Button variant="contained" href={step.to}>
          {step.action}
        </Button>
      ) : null}
    </SurfaceCard>
  );
}
