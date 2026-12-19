import { Button } from '@mariliz/ui-kit';

import { goToStage } from './stage-section';
import styles from '../engineering-cycle.module.scss';

/**
 * As três aprovações que não se confundem: só a primeira é do Spock. As outras duas acontecem no provedor, e o Spock não as faz nem
 * as lê como decisão (o painel do PR só mostra o que o provedor registrou).
 */
export function ApprovalsNote() {
  return (
    <section className={styles.section} aria-label="O que cada aprovação significa">
      <h3 className={styles.subtitle}>Três coisas diferentes</h3>
      <ul className={styles.approvals}>
        <li className={styles.approval}>
          <strong>Aprovar a avaliação do Spock</strong>
          <p>Você concorda com o que o Spock mediu. Fica na etapa Entrega. Não aprova o pull request.</p>
          <Button variant="text" size="small" onClick={() => goToStage('delivery')}>
            Ir para Entrega
          </Button>
        </li>
        <li className={`${styles.approval} ${styles.outside}`}>
          <strong>Aprovar o pull request</strong>
          <p>No provedor, fora do Spock.</p>
        </li>
        <li className={`${styles.approval} ${styles.outside}`}>
          <strong>Fazer o merge</strong>
          <p>No provedor, fora do Spock. Nunca é automático.</p>
        </li>
      </ul>
    </section>
  );
}
