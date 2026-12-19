import { describe, expect, it } from 'vitest';

import type { HubEntry } from '../../domain/hub-entry';
import {
  applyFilters,
  applyScope,
  bucketOf,
  countByKind,
  countByStatus,
  formatHubMeta,
  groupEntries,
  NO_FILTERS
} from '../../domain/hub-filter';

const entry = (id: string, overrides: Partial<HubEntry> = {}): HubEntry => ({
  id,
  kind: 'service',
  provider: 'github',
  name: id,
  detail: '',
  health: 'ok',
  statusLabel: 'Conectada',
  tone: 'success',
  checkedAt: null,
  failure: null,
  projects: null,
  manageTo: '/integracoes',
  recheck: null,
  ...overrides
});

const entries: HubEntry[] = [
  entry('github', { name: 'GitHub da equipe', detail: 'GitHub · octo' }),
  entry('jira', { name: 'Jira', health: 'attention', statusLabel: 'Com erro', tone: 'danger' }),
  entry('aws', {
    kind: 'cloud',
    name: 'AWS',
    detail: 'Amazon Web Services',
    health: 'stale',
    statusLabel: 'Conferir de novo'
  }),
  entry('gcp', { kind: 'cloud', name: 'Google Cloud', health: 'available', statusLabel: 'Disponível' }),
  entry('openai', { kind: 'model', name: 'OpenAI', health: 'untested', statusLabel: 'Ainda não conferida' })
];

describe('hub · filtros', () => {
  it('"conectadas" inclui as que estão bem, as antigas e as ainda não conferidas', () => {
    expect(entries.map(bucketOf)).toEqual(['connected', 'attention', 'connected', 'available', 'connected']);
  });

  it('a busca ignora acento e caixa e olha nome, conta, tipo e estado', () => {
    const find = (query: string) => applyFilters(entries, { ...NO_FILTERS, query }).map((e) => e.id);

    expect(find('GITHUB')).toEqual(['github']);
    expect(find('nuvem')).toEqual(['aws', 'gcp']);
    expect(find('amazon')).toEqual(['aws']);
    expect(find('conferida')).toEqual(['openai']);
    expect(find('  ')).toHaveLength(entries.length);
  });

  it('estado e tipo se combinam', () => {
    expect(applyFilters(entries, { ...NO_FILTERS, status: 'connected', kind: 'cloud' }).map((e) => e.id)).toEqual([
      'aws'
    ]);
  });

  it('os números dos chips de estado respeitam a busca e o tipo, e os do tipo respeitam a busca', () => {
    const scoped = applyScope(entries, { query: '', kind: 'cloud' });

    expect(countByStatus(scoped)).toEqual({ all: 2, attention: 0, connected: 1, available: 1 });
    expect(countByKind(entries)).toEqual({ all: 5, service: 2, cloud: 2, model: 1 });
  });

  it('agrupa pela urgência: atenção, depois conectadas, depois disponíveis, sem grupo vazio', () => {
    expect(groupEntries(entries).map((group) => [group.id, group.entries.length])).toEqual([
      ['attention', 1],
      ['connected', 3],
      ['available', 1]
    ]);
    expect(groupEntries(entries.filter((e) => e.health === 'ok')).map((group) => group.id)).toEqual(['connected']);
  });

  it('a meta do cabeçalho junta total e atenção sem parágrafo', () => {
    expect(formatHubMeta(1, 0)).toBe('1 disponível');
    expect(formatHubMeta(9, 0)).toBe('9 disponíveis');
    expect(formatHubMeta(9, 1)).toBe('9 disponíveis · 1 precisa de atenção');
    expect(formatHubMeta(9, 2)).toBe('9 disponíveis · 2 precisam de atenção');
  });
});
