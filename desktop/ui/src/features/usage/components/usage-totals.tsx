import { SurfaceCard } from '@/shared/components';
import type { RunUsage } from '@/shared/schema';

import { formatCount, formatDurationMs, formatUsd } from '../domain/usage-format';
import styles from './usage-totals.module.scss';

/** Número em destaque, rótulo antes dele na ordem do documento: o leitor de tela ouve o que é antes de ouvir quanto. */
export function UsageTotals({ totals, costUsd }: { totals: RunUsage['totals']; costUsd: number }) {
  const figures: { label: string; value: string; tone?: string }[] = [
    { label: 'Execuções', value: formatCount(totals.runs) },
    { label: 'Chamadas ao modelo', value: formatCount(totals.calls) },
    { label: 'Tokens de entrada', value: formatCount(totals.inputTokens) },
    { label: 'Tokens de saída', value: formatCount(totals.outputTokens) },
    { label: 'Custo estimado (USD)', value: formatUsd(costUsd) },
    { label: 'Latência total', value: formatDurationMs(totals.durationMs ?? 0) },
    { label: 'Execuções com erro', value: formatCount(totals.failedRuns ?? 0), tone: styles.danger }
  ];

  return (
    <ul className={styles.ledger} aria-label="Resumo do período">
      {figures.map(({ label, value, tone }) => (
        <li key={label}>
          <SurfaceCard tone="flush" className={styles.card}>
            <p className={styles.label}>{label}</p>
            <p className={tone ? `${styles.value} ${tone}` : styles.value}>{value}</p>
          </SurfaceCard>
        </li>
      ))}
    </ul>
  );
}
