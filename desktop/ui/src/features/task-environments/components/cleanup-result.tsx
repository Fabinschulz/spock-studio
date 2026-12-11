import { StatusChip } from '@/shared/components/ui';
import { useEffect, useRef } from 'react';

import { outcomeSummary, type OutcomeView } from '../domain/environment-cleanup';
import styles from './environment-cleanup.module.scss';

/**
 * O que aconteceu com cada item que a pessoa mandou limpar: saiu, ou ficou e por quê. A confirmação que ela acabou de usar
 * some, então o foco vai para cá em vez de cair no início da página.
 */
export function CleanupResult({ view }: { view: OutcomeView }) {
  const root = useRef<HTMLDivElement>(null);
  useEffect(() => root.current?.focus(), []);

  return (
    <div ref={root} tabIndex={-1} className={styles.result}>
      <p role="status" className={styles.resultSummary}>
        {outcomeSummary(view)}
      </p>
      <ul role="list" className={styles.resultRows} aria-label="Resultado da limpeza">
        {view.rows.map((row) => (
          <li key={`${row.kind}:${row.id}`}>
            <StatusChip tone={row.removed ? 'success' : 'warning'}>{row.removed ? 'Saiu' : 'Ficou'}</StatusChip>
            <span className={styles.resultLabel}>{row.label}</span>
            {row.reason ? <span className={styles.hint}>{row.reason}</span> : null}
          </li>
        ))}
      </ul>
    </div>
  );
}
