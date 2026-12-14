import { CatalogCard, EmptyState, MetricGrid, MetricItem, StatusChip } from '@/shared/components';
import { useLocale } from '@/shared/i18n';
import { executionPath } from '@/shared/routing';
import type { RunItem } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';

import { displayRunState, runOriginLabel, runStateTone } from '../domain/labels';
import type { RoutineRunStats } from '../domain/run-stats';
import styles from '../routines-page.module.scss';

export function RoutineRuns({ runs, stats }: { runs: RunItem[]; stats: RoutineRunStats }) {
  const { t } = useLocale();

  return (
    <div className={styles.runs}>
      <MetricGrid aria-label={t('routines.sectionStats')} density="compact">
        <MetricItem label={t('routines.statsRunsLabel')} value={stats.total} />
        <MetricItem label={t('routines.statsSuccessLabel')} value={stats.completed} />
        <MetricItem
          label={t('routines.statsFailedLabel')}
          value={stats.failed}
          tone={stats.failed ? 'danger' : 'neutral'}
        />
      </MetricGrid>

      {Object.keys(stats.origins).length > 0 ? (
        <ul className={styles.originList} aria-label={t('routines.statsOrigins')}>
          {Object.entries(stats.origins).map(([origin, count]) => (
            <li key={origin}>{t('routines.statsOrigin', { origin: `${origin} (${count})` })}</li>
          ))}
        </ul>
      ) : null}

      {runs.length === 0 ? (
        <EmptyState title={t('routines.runsEmpty')}>{t('routines.runsEmptyHint')}</EmptyState>
      ) : (
        <ul className={styles.cardList}>
          {runs.map((run) => (
            <li key={run.runId} className={styles.cardItem}>
              <CatalogCard
                title={run.routineName ?? run.runId}
                description={formatEngineDate(run.startedAt)}
                badge={<StatusChip tone={runStateTone(run)}>{displayRunState(run)}</StatusChip>}
                action={
                  <Button type="button" variant="text" size="small" href={executionPath(run.runId)}>
                    {t('routines.openRun')}
                  </Button>
                }
              >
                <p className={styles.meta}>
                  {runOriginLabel(run, t)}
                  {run.error ? ` · ${run.error}` : ''}
                </p>
              </CatalogCard>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
