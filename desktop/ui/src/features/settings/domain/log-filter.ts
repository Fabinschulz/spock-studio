import { matchesText } from '@/shared/utils';

import type { LogLine } from './diagnostic-log';

export type SourceFilter = 'all' | LogLine['source'];

export interface LogFilters {
  source: SourceFilter;
  query: string;
}

export const NO_LOG_FILTERS: LogFilters = { source: 'all', query: '' };

export const SOURCE_FILTERS: readonly { id: SourceFilter; label: string }[] = [
  { id: 'all', label: 'Tudo' },
  { id: 'motor', label: 'Motor' },
  { id: 'host', label: 'Aplicativo' }
];

/** Quem procura uma falha digita um pedaço da mensagem: a busca olha o texto da linha e a origem. */
function matchesQuery(line: LogLine, query: string): boolean {
  return matchesText(`${line.message} ${line.source === 'motor' ? 'motor' : 'aplicativo host'}`, query);
}

/** A origem não entra nos números dos chips de origem: eles dizem quantas linhas haveria se a pessoa os escolhesse. */
export function countBySource(lines: readonly LogLine[], query: string): Record<SourceFilter, number> {
  const matching = lines.filter((line) => matchesQuery(line, query));
  return {
    all: matching.length,
    motor: matching.filter((line) => line.source === 'motor').length,
    host: matching.filter((line) => line.source === 'host').length
  };
}

export function filterLog(lines: readonly LogLine[], filters: LogFilters): LogLine[] {
  return lines.filter(
    (line) => (filters.source === 'all' || line.source === filters.source) && matchesQuery(line, filters.query)
  );
}
