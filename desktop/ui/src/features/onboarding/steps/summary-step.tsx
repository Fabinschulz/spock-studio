import { InlineNotice, StatusChip } from '@/shared/components';

import type { SummaryRow, SummaryState } from '../domain/summary';
import styles from '../onboarding.module.scss';

const CHIP: Record<SummaryState, { tone: 'success' | 'warning' | 'neutral'; label: string }> = {
  done: { tone: 'success', label: 'Pronto' },
  pending: { tone: 'warning', label: 'Pendente' },
  unknown: { tone: 'neutral', label: 'Sem leitura' }
};

export function SummaryStep({ rows }: { rows: readonly SummaryRow[] }) {
  const pending = rows.some((row) => row.state !== 'done');
  return (
    <>
      <ul className={styles.list} aria-label="Resumo da configuração">
        {rows.map((row) => (
          <li key={row.id} className={styles.connection}>
            <div className={styles.connectionHead}>
              <span className={styles.connectionName}>{row.label}</span>
              <StatusChip tone={CHIP[row.state].tone}>{CHIP[row.state].label}</StatusChip>
            </div>
            <p className={styles.muted}>{row.text}</p>
          </li>
        ))}
      </ul>
      {pending ? (
        <InlineNotice tone="info">
          Dá para concluir assim. O que ficou pendente aparece nos primeiros passos do Início e em Conexões.
        </InlineNotice>
      ) : null}
    </>
  );
}
