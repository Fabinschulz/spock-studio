import { InlineNotice, StatusChip } from '@/shared/components/ui';
import type { CriticalAnalysis } from '@/shared/schema/delivery-decision';

import { CAUSE_HINT, CAUSE_LABEL, REOPEN_RESULT_LABEL, START_BASIS_LABEL } from '../domain/labels';
import styles from './delivery-decision-panel.module.scss';

/**
 * A análise crítica como o motor a calculou: cada divergência com a regra que a classificou e o dado que sustenta a regra. É uma hipótese para a
 * pessoa conferir, e por isso o texto diz de onde veio cada causa, em vez de afirmá-la.
 */
export function AnalysisView({ analysis }: { analysis: CriticalAnalysis }) {
  const { divergences, reopen } = analysis;
  return (
    <div className={styles.section}>
      <p className={styles.lead}>
        Causa principal: <StatusChip tone="info">{CAUSE_LABEL[analysis.primaryCause]}</StatusChip>{' '}
        <span className={styles.muted}>{CAUSE_HINT[analysis.primaryCause]}.</span>
      </p>

      {divergences.length === 0 ? (
        <InlineNotice tone="info">
          Nenhum indicador mediu divergência. Aponte a que você viu (arquivo ou critério) para o Spock registrar.
        </InlineNotice>
      ) : (
        <ul className={styles.list} aria-label="Divergências">
          {divergences.map((item) => (
            <li key={item.id} className={styles.row}>
              <span className={styles.rowHead}>
                <StatusChip tone={item.cause === 'undetermined' ? 'neutral' : 'warning'}>
                  {CAUSE_LABEL[item.cause]}
                </StatusChip>
                <span className={styles.rule}>{item.ruleId}</span>
              </span>
              <p>{item.description}</p>
              {item.evidence.map((evidence) => (
                <p key={`${evidence.kind}:${evidence.ref}`} className={styles.muted}>
                  {evidence.detail} ({evidence.kind}: {evidence.ref})
                </p>
              ))}
              <p>{item.proposal}</p>
            </li>
          ))}
        </ul>
      )}

      <h4 className={styles.subtitle}>Passos que serão refeitos</h4>
      {reopen.length === 0 ? (
        <p className={styles.lead}>
          Nenhum: {START_BASIS_LABEL[analysis.startBasis]}. Diga de que passo recomeçar para o Spock reabrir.
        </p>
      ) : (
        <ol className={styles.list} aria-label="Passos que serão refeitos">
          {reopen.map((step) => (
            <li key={step.stepId} className={styles.row}>
              <span className={styles.rowHead}>
                <strong>{step.name}</strong>
                <span className={styles.muted}>hoje: {step.state}</span>
              </span>
              <p className={styles.muted}>{step.reason}</p>
            </li>
          ))}
        </ol>
      )}
      {reopen.length > 0 ? (
        <p className={styles.muted}>
          Os artefatos que já existiam ficam guardados, marcados como substituídos. Base:{' '}
          {START_BASIS_LABEL[analysis.startBasis]}.
        </p>
      ) : null}
      {analysis.limitations.length > 0 ? (
        <details>
          <summary>O que esta análise não faz</summary>
          <ul className={styles.list}>
            {analysis.limitations.map((limitation) => (
              <li key={limitation} className={styles.muted}>
                {limitation}
              </li>
            ))}
          </ul>
        </details>
      ) : null}
    </div>
  );
}

export function reopenResultLabel(result: string): string {
  return REOPEN_RESULT_LABEL[result] ?? result;
}
