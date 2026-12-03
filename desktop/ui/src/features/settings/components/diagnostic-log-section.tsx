import { EmptyState, PageSection, ResourceView } from '@/shared/components';
import type { Resource } from '@/shared/hooks';
import { useLocale } from '@/shared/i18n';
import { Button, TextField } from '@mariliz/ui-kit';
import { useState } from 'react';

import type { LogLine } from '../domain/diagnostic-log';
import { countBySource, filterLog, NO_LOG_FILTERS, SOURCE_FILTERS } from '../domain/log-filter';
import styles from './diagnostic-log-section.module.scss';

const SHOWN = 50;

export function LogList({ lines }: { lines: readonly LogLine[] }) {
  const { t, locale } = useLocale();
  if (lines.length === 0) return <EmptyState>{t('diagnostics.logEmpty')}</EmptyState>;

  const timeOf = (atMs: number) =>
    new Date(atMs).toLocaleString(locale, {
      day: '2-digit',
      month: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit'
    });

  const sourceLabel = (source: LogLine['source']) =>
    source === 'motor' ? t('diagnostics.sourceMotor') : t('diagnostics.sourceHost');

  return (
    <ol className={styles.log}>
      {[...lines]
        .reverse()
        .slice(0, SHOWN)
        .map((line) => (
          <li key={`${line.atMs}-${line.source}-${line.message}`} className={styles.line}>
            <span className={styles.time}>{timeOf(line.atMs)}</span>
            <span className={styles.source}>{sourceLabel(line.source)}</span>
            <span className={styles.message}>
              {line.message}
              {line.count > 1 ? ` (×${line.count})` : ''}
            </span>
          </li>
        ))}
    </ol>
  );
}

/** Quem investiga uma falha procura uma palavra ou separa o que é do motor do que é do aplicativo. */
function FilterableLog({ lines }: { lines: readonly LogLine[] }) {
  const { t } = useLocale();
  const [filters, setFilters] = useState(NO_LOG_FILTERS);
  const counts = countBySource(lines, filters.query);
  const filtered = filterLog(lines, filters);

  return (
    <>
      <div className={styles.filters}>
        <TextField
          label={t('diagnostics.logSearch')}
          type="search"
          size="small"
          className={styles.search}
          value={filters.query}
          onChange={(event) => setFilters({ ...filters, query: event.target.value })}
          placeholder={t('diagnostics.logSearchPlaceholder')}
        />
        <div className={styles.chips} role="group" aria-label={t('diagnostics.logFilterAria')}>
          {SOURCE_FILTERS.map((filter) => (
            <Button
              key={filter.id}
              type="button"
              size="small"
              variant={filters.source === filter.id ? 'contained' : 'outlined'}
              aria-pressed={filters.source === filter.id}
              onClick={() => setFilters({ ...filters, source: filter.id })}
            >
              {filter.label} ({counts[filter.id]})
            </Button>
          ))}
        </div>
      </div>
      {filtered.length > SHOWN ? (
        <p className={styles.note} role="status">
          {t('diagnostics.logTruncated', { shown: SHOWN, total: filtered.length })}
        </p>
      ) : null}
      {filtered.length === 0 && lines.length > 0 ? (
        <EmptyState>{t('diagnostics.logNoMatch')}</EmptyState>
      ) : (
        <LogList lines={filtered} />
      )}
    </>
  );
}

export function DiagnosticLogSection({ log, hosted }: { log: Resource<LogLine[]>; hosted: boolean }) {
  const { t } = useLocale();
  return (
    <PageSection
      title={t('diagnostics.logTitle')}
      description={t('diagnostics.logDescription')}
      action={
        hosted ? (
          <Button variant="outlined" onClick={log.reload}>
            {t('diagnostics.logRefresh')}
          </Button>
        ) : undefined
      }
    >
      {hosted ? (
        <ResourceView resource={log} loading={t('diagnostics.logLoading')} fallbackError={t('diagnostics.logError')}>
          {(lines) => <FilterableLog lines={lines} />}
        </ResourceView>
      ) : (
        <EmptyState>{t('diagnostics.logEmptyHost')}</EmptyState>
      )}
    </PageSection>
  );
}
