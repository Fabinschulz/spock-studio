import type { RunUsage } from '@/shared/schema';

import { formatCount } from '../domain/usage-format';
import styles from './usage-totals.module.scss';

/** Número em destaque, rótulo antes dele na ordem do documento: o leitor de tela ouve o que é antes de ouvir quanto. */
export function UsageTotals({ totals }: { totals: RunUsage['totals'] }) {
  const figures = [
    { label: 'Execuções', value: totals.runs },
    { label: 'Chamadas ao modelo', value: totals.calls },
    { label: 'Tokens de entrada', value: totals.inputTokens },
    { label: 'Tokens de saída', value: totals.outputTokens }
  ];

  return (
    <dl className={styles.figures}>
      {figures.map(({ label, value }) => (
        <div key={label} className={styles.figure}>
          <dt>{label}</dt>
          <dd>{formatCount(value)}</dd>
        </div>
      ))}
    </dl>
  );
}
