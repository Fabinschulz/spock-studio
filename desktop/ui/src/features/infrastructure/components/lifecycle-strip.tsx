import { Disclosure, StatusChip, SurfaceCard } from '@/shared/components';

import styles from '../infrastructure-page.module.scss';
import { LIFECYCLE, LIFECYCLE_MODE } from '../domain/labels';

/** Faixa compacta do ciclo; o texto de cada etapa fica no disclosure para não empurrar a tela. */
export function LifecycleStrip() {
  return (
    <div className={styles.lifecycleWrap}>
      <ol className={styles.lifecycle} aria-label="Ciclo de uma mudança de infraestrutura">
        {LIFECYCLE.map((stage, index) => (
          <li key={stage.id} className={styles.stage} data-available={stage.available}>
            <span className={styles.stageIndex}>{index + 1}</span>
            <span className={styles.rowTitle}>{stage.label}</span>
            <StatusChip tone={LIFECYCLE_MODE[stage.mode].tone}>{LIFECYCLE_MODE[stage.mode].label}</StatusChip>
            {!stage.available ? <span className={styles.hint}>Próxima entrega</span> : null}
          </li>
        ))}
      </ol>
      <Disclosure summary="O que cada etapa faz">
        <ul className={styles.lifecycleGuide} aria-label="Detalhe das etapas">
          {LIFECYCLE.map((stage) => (
            <li key={stage.id}>
              <SurfaceCard className={styles.lifecycleGuideCard}>
                <p className={styles.rowTitle}>{stage.label}</p>
                <p className={styles.hint}>{stage.description}</p>
              </SurfaceCard>
            </li>
          ))}
        </ul>
      </Disclosure>
    </div>
  );
}
