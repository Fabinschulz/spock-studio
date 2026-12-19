import { describe, expect, it } from 'vitest';

import type { LogLine } from '../../domain/diagnostic-log';
import { countBySource, filterLog, NO_LOG_FILTERS } from '../../domain/log-filter';

const line = (atMs: number, source: LogLine['source'], message: string): LogLine => ({
  atMs,
  source,
  message,
  count: 1
});

const lines = [
  line(1, 'motor', 'Motor iniciado'),
  line(2, 'host', 'Janela criada'),
  line(3, 'motor', 'Falha ao ler o índice de conhecimento'),
  line(4, 'host', 'Falha ao abrir a pasta')
];

describe('registro · filtros', () => {
  it('sem filtro, mostra tudo na ordem em que veio', () => {
    expect(filterLog(lines, NO_LOG_FILTERS)).toEqual(lines);
  });

  it('filtra pela origem', () => {
    expect(filterLog(lines, { source: 'host', query: '' }).map((entry) => entry.atMs)).toEqual([2, 4]);
  });

  it('a busca ignora acento e caixa, e se combina com a origem', () => {
    expect(filterLog(lines, { source: 'all', query: 'INDICE' }).map((entry) => entry.atMs)).toEqual([3]);
    expect(filterLog(lines, { source: 'motor', query: 'falha' }).map((entry) => entry.atMs)).toEqual([3]);
  });

  it('os números dos chips respeitam a busca mas não a origem escolhida', () => {
    expect(countBySource(lines, 'falha')).toEqual({ all: 2, motor: 1, host: 1 });
    expect(countBySource(lines, '')).toEqual({ all: 4, motor: 2, host: 2 });
  });
});
