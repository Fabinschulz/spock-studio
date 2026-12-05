import { SurfaceCard } from '@/shared/components';
import type { RunList } from '@/shared/schema';

import styles from './run-stats-row.module.scss';

type Summary = RunList['summary'];

const CARDS: { key: keyof Pick<Summary, 'total' | 'running' | 'completed' | 'failed'>; label: string; tone?: string }[] =
  [
    { key: 'total', label: 'Total' },
    { key: 'running', label: 'Em andamento', tone: styles.info },
    { key: 'completed', label: 'Concluídas', tone: styles.success },
    { key: 'failed', label: 'Com erro', tone: styles.danger }
  ];

export function RunStatsRow({ summary }: { summary: Summary }) {
  return (
    <ul className={styles.row} aria-label="Resumo das execuções">
      {CARDS.map(({ key, label, tone }) => (
        <li key={key}>
          <SurfaceCard tone="flush" className={styles.card}>
            <p className={styles.label}>{label}</p>
            <p className={tone ? `${styles.value} ${tone}` : styles.value}>{summary[key]}</p>
            {key === 'total' && summary.awaitingApproval > 0 ? (
              <p className={styles.hint}>{summary.awaitingApproval} aguardando aprovação</p>
            ) : null}
          </SurfaceCard>
        </li>
      ))}
    </ul>
  );
}