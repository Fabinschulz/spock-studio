import { STEP_STATE_LABEL } from '@/features/pipeline-task';
import { StatusChip } from '@/shared/components/ui';

import type { StepRow } from '../../domain/cycle-stages';
import { FEED_TEXT } from '../../domain/labels';
import styles from '../engineering-cycle.module.scss';

const BASIS_TEXT = { observed: 'Visto pelo Spock', declared: 'Declarado' } as const;

/**
 * Os passos do contrato que a etapa agrupa: estado, quem alimenta e se há artefato (e de onde veio). O que o motor não disse
 * aparece como "não informado"; passo sem registro aparece como "Sem registro", nunca como concluído.
 */
export function StepRows({ steps, label }: { steps: readonly StepRow[]; label: string }) {
  if (steps.length === 0) return <p className={styles.muted}>Nenhum passo do contrato pertence a esta etapa.</p>;
  return (
    <ul className={styles.plain} aria-label={label}>
      {steps.map((row) => (
        <li key={row.id}>
          <div className={styles.row}>
            <span className={styles.rowName}>{row.name}</span>
            <StatusChip tone={row.state === 'done' ? 'success' : row.state === 'failed' ? 'danger' : 'neutral'}>
              {STEP_STATE_LABEL[row.state]}
            </StatusChip>
            <StatusChip tone={row.basis === 'observed' ? 'success' : row.basis === 'declared' ? 'info' : 'neutral'}>
              {row.basis ? BASIS_TEXT[row.basis] : 'Sem registro'}
            </StatusChip>
            <span className={styles.muted}>
              {row.feed ? (FEED_TEXT[row.feed] ?? row.feed) : 'Produtor não informado'}
            </span>
          </div>
          {row.reason ? <p className={styles.detail}>Dispensado: {row.reason}</p> : null}
          {row.note ? <p className={styles.detail}>{row.note}</p> : null}
          {row.state !== 'done' && row.applicability !== 'dismissed' && row.state !== 'skipped'
            ? row.missing.map((text) => (
                <p key={text} className={styles.detail}>
                  {text}
                </p>
              ))
            : null}
        </li>
      ))}
    </ul>
  );
}
