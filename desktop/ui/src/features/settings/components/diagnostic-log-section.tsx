import { EmptyState, InputField, PageSection, ResourceView } from '@/shared/components';
import type { Resource } from '@/shared/hooks';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import type { LogLine } from '../domain/diagnostic-log';
import { countBySource, filterLog, NO_LOG_FILTERS, SOURCE_FILTERS } from '../domain/log-filter';
import styles from './diagnostic-log-section.module.scss';

const SHOWN = 50;

const timeOf = (atMs: number) =>
  new Date(atMs).toLocaleString('pt-BR', {
    day: '2-digit',
    month: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit'
  });

// O texto copiado para o suporte continua com a origem técnica (`[motor]`, `[host]`).
const SOURCE: Record<LogLine['source'], string> = { motor: 'Motor', host: 'Aplicativo' };

export function LogList({ lines }: { lines: readonly LogLine[] }) {
  if (lines.length === 0) return <EmptyState>Nenhuma linha ainda.</EmptyState>;

  return (
    <ol className={styles.log}>
      {[...lines]
        .reverse()
        .slice(0, SHOWN)
        .map((line) => (
          <li key={`${line.atMs}-${line.source}-${line.message}`} className={styles.line}>
            <span className={styles.time}>{timeOf(line.atMs)}</span>
            <span className={styles.source}>{SOURCE[line.source]}</span>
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
  const [filters, setFilters] = useState(NO_LOG_FILTERS);
  const counts = countBySource(lines, filters.query);
  const filtered = filterLog(lines, filters);

  return (
    <>
      <div className={styles.filters}>
        <InputField
          label="Buscar no registro"
          type="search"
          size="small"
          className={styles.search}
          value={filters.query}
          onChange={(event) => setFilters({ ...filters, query: event.target.value })}
          placeholder="Um pedaço da mensagem"
        />
        <div className={styles.chips} role="group" aria-label="Filtrar por origem">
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
          Mostrando as {SHOWN} linhas mais recentes de {filtered.length}. Refine a busca para ver as outras.
        </p>
      ) : null}
      {filtered.length === 0 && lines.length > 0 ? (
        <EmptyState>Nenhuma linha combina com a busca e a origem escolhidas.</EmptyState>
      ) : (
        <LogList lines={filtered} />
      )}
    </>
  );
}

export function DiagnosticLogSection({ log, hosted }: { log: Resource<LogLine[]>; hosted: boolean }) {
  return (
    <PageSection
      title="Registro recente"
      description="As últimas linhas do motor e do aplicativo. Chaves e caminhos de pasta são trocados por marcadores antes de aparecer aqui."
      action={
        hosted ? (
          <Button variant="outlined" onClick={log.reload}>
            Atualizar
          </Button>
        ) : undefined
      }
    >
      {hosted ? (
        <ResourceView resource={log} loading="Lendo o registro…" fallbackError="Não foi possível ler o registro.">
          {(lines) => <FilterableLog lines={lines} />}
        </ResourceView>
      ) : (
        <EmptyState>Sem motor local, não há registro nesta prévia.</EmptyState>
      )}
    </PageSection>
  );
}
