import { Disclosure, StageTimeline, StatusLabel } from '@/shared/components';

import styles from '../../infrastructure-page.module.scss';
import { LIFECYCLE, LIFECYCLE_MODE } from '../../domain/labels';

/** As etapas em sequência, com o que cada uma muda; o texto de cada etapa fica no detalhe para não empurrar a tela. */
export function LifecycleStrip() {
  const stages = LIFECYCLE.map((stage) => {
    const mode = LIFECYCLE_MODE[stage.mode];
    return {
      id: stage.id,
      label: stage.label,
      tone: mode.tone,
      status: <StatusLabel tone={mode.tone}>{mode.label}</StatusLabel>
    };
  });

  return (
    <div className={styles.lifecycleWrap}>
      <StageTimeline aria-label="Ciclo de uma mudança de infraestrutura" stages={stages} />
      <Disclosure summary="O que cada etapa faz">
        <dl className={styles.lifecycleGuide} aria-label="Detalhe das etapas">
          {LIFECYCLE.map((stage) => (
            <div key={stage.id}>
              <dt className={styles.rowTitle}>{stage.label}</dt>
              <dd className={styles.hint}>{stage.description}</dd>
            </div>
          ))}
        </dl>
      </Disclosure>
    </div>
  );
}
