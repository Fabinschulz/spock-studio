import { Button } from '@mariliz/ui-kit';
import { useId } from 'react';

import type { OverviewNextStep } from '../domain/next-step';
import styles from '../project-page.module.scss';

/** Uma sugestão só, com um botão: o resumo diz o que há e o que fazer com isso. */
export function OverviewNextStepBanner({ step }: { step: OverviewNextStep }) {
  const titleId = useId();

  return (
    <section className={styles.nextStep} aria-labelledby={titleId}>
      <div className={styles.nextStepText}>
        <h2 id={titleId} className={styles.nextStepTitle}>
          {step.title}
        </h2>
        <p className={styles.nextStepHint}>{step.text}</p>
      </div>
      <Button variant="contained" href={step.to}>
        {step.action}
      </Button>
    </section>
  );
}
