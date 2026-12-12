import { StatusChip } from '@/shared/components/ui';
import type { DecisionRecord } from '@/shared/schema/delivery-decision';

import { DECISION_LABEL, formatWhen } from '../domain/labels';
import { reopenResultLabel } from './analysis-view';
import styles from './delivery-decision-panel.module.scss';

/** As decisões, da mais nova para a mais antiga. Nenhuma é apagada: a seguinte vira outra linha. */
export function HistorySection({ decisions }: { decisions: readonly DecisionRecord[] }) {
  if (decisions.length === 0) {
    return <p className={styles.muted}>Nenhuma decisão ainda sobre esta entrega.</p>;
  }
  return (
    <ul className={styles.list} aria-label="Decisões já tomadas">
      {[...decisions].reverse().map((decision) => (
        <li key={decision.id} className={styles.row}>
          <span className={styles.rowHead}>
            <StatusChip tone={decision.kind === 'approve_evaluation' ? 'success' : 'warning'}>
              {DECISION_LABEL[decision.kind]}
            </StatusChip>
            <span className={styles.muted}>
              iteração {decision.iteration} · {formatWhen(decision.at)}
            </span>
          </span>
          <p>{decision.reason}</p>
          {decision.problem ? <p className={styles.muted}>Problema: {decision.problem}</p> : null}
          {decision.expected ? <p className={styles.muted}>Esperado: {decision.expected}</p> : null}
          {decision.analysis ? (
            <p className={styles.muted}>
              {decision.analysis.divergences.length} divergência(s) · {decision.preserved.length} artefato(s)
              preservado(s)
            </p>
          ) : null}
          {decision.reopened.length > 0 ? (
            <p className={styles.muted}>
              {decision.reopened.map((step) => `${step.stepId}: ${reopenResultLabel(step.result)}`).join(' · ')}
            </p>
          ) : null}
          {decision.scope?.newVersion ? (
            <p className={styles.muted}>
              O escopo mudou: o plano foi da versão {decision.scope.fromVersion} para a {decision.scope.newVersion}.
            </p>
          ) : null}
        </li>
      ))}
    </ul>
  );
}
