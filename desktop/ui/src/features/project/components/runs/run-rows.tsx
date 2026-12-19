import { StatusGlyph } from '@/shared/components';
import { executionPath } from '@/shared/routing';
import type { RunSummary } from '@/shared/schema';
import { formatRecentDateTime, runKindLabel, runStateLabel } from '@/shared/utils';
import { Link } from 'react-router';

import { runEffectText, runStateGlyph } from '../../domain/run-labels';
import styles from './run-rows.module.scss';

function formatRunDate(startedAt: string): string {
  const ms = Date.parse(startedAt);
  return Number.isNaN(ms) ? startedAt : formatRecentDateTime(ms);
}

/** Uma linha por execução: o estado com forma e texto, o tipo (que abre a execução), o efeito e quando começou. */
export function RunRows({ runs, label }: { runs: readonly RunSummary[]; label: string }) {
  return (
    <ul className={styles.rows} aria-label={label}>
      {runs.map((run) => (
        <li key={run.runId} className={styles.row}>
          <span className={styles.state}>
            <StatusGlyph state={runStateGlyph(run.state)} label={runStateLabel(run.state)} />
            {runStateLabel(run.state)}
          </span>
          <Link to={executionPath(run.runId)} className={styles.kind}>
            {runKindLabel(run.kind)}
          </Link>
          <span className={styles.effect}>{runEffectText(run)}</span>
          <span className={styles.when}>{formatRunDate(run.startedAt)}</span>
        </li>
      ))}
    </ul>
  );
}
