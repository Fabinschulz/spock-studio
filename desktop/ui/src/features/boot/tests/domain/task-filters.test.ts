import type { OpenWorkItem } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import {
  clearing,
  DEFAULT_FILTERS,
  facetsOf,
  isFilterOn,
  matchesFilters,
  NO_ASSIGNEE,
  priorityBandOf,
  type TaskFilters
} from '../../domain/task-filters';

const NOW = new Date('2026-12-10T12:00:00Z');

const item = (over: Partial<OpenWorkItem> = {}): OpenWorkItem => ({
  source: 'jira',
  key: 'APP-1',
  title: 'Conflito de gravação no aviso',
  type: 'Task',
  status: 'A fazer',
  statusCategory: 'todo',
  priority: null,
  url: '',
  updatedAt: '2026-12-09T12:00:00Z',
  assignees: ['ana'],
  ...over
});

const filters = (over: Partial<TaskFilters>): TaskFilters => ({ ...DEFAULT_FILTERS, ...over });

describe('matchesFilters', () => {
  it('sem filtro, tudo passa', () => {
    expect(matchesFilters(item(), DEFAULT_FILTERS, NOW)).toBe(true);
  });

  it('a busca acha pela chave e pelo título, sem ligar para acento e caixa', () => {
    expect(matchesFilters(item(), filters({ query: 'app-1' }), NOW)).toBe(true);
    expect(matchesFilters(item(), filters({ query: 'GRAVACAO aviso' }), NOW)).toBe(true);
    expect(matchesFilters(item(), filters({ query: 'migrations' }), NOW)).toBe(false);
  });

  it('situação, tipo e prioridade comparam pela família, não pelo texto do provedor', () => {
    const bug = item({ type: 'Defeito', priority: 'Highest', statusCategory: 'inProgress' });
    expect(matchesFilters(bug, filters({ status: 'inProgress' }), NOW)).toBe(true);
    expect(matchesFilters(bug, filters({ status: 'todo' }), NOW)).toBe(false);
    expect(matchesFilters(bug, filters({ kind: 'bug' }), NOW)).toBe(true);
    expect(matchesFilters(bug, filters({ priority: 'high' }), NOW)).toBe(true);
    expect(matchesFilters(bug, filters({ priority: 'low' }), NOW)).toBe(false);
  });

  it('responsável: por nome, ou sem ninguém', () => {
    expect(matchesFilters(item(), filters({ assignee: 'ana' }), NOW)).toBe(true);
    expect(matchesFilters(item(), filters({ assignee: 'rui' }), NOW)).toBe(false);
    expect(matchesFilters(item(), filters({ assignee: NO_ASSIGNEE }), NOW)).toBe(false);
    expect(matchesFilters(item({ assignees: [] }), filters({ assignee: NO_ASSIGNEE }), NOW)).toBe(true);
  });

  it('parada: só a que passou de 30 dias sem mudança', () => {
    expect(matchesFilters(item(), filters({ stale: true }), NOW)).toBe(false);
    expect(matchesFilters(item({ updatedAt: '2026-10-01T12:00:00Z' }), filters({ stale: true }), NOW)).toBe(true);
  });

  it('vários filtros valem juntos', () => {
    const task = item({ type: 'Bug', assignees: [] });
    expect(matchesFilters(task, filters({ kind: 'bug', assignee: NO_ASSIGNEE }), NOW)).toBe(true);
    expect(matchesFilters(task, filters({ kind: 'bug', query: 'migrations' }), NOW)).toBe(false);
  });
});

describe('priorityBandOf', () => {
  it.each([
    ['Highest', 'high'],
    ['High', 'high'],
    ['Medium', 'medium'],
    ['Low', 'low'],
    ['Sem pressa', 'other'],
    [null, 'none']
  ])('%s vira %s', (priority, band) => {
    expect(priorityBandOf({ priority })).toBe(band);
  });
});

describe('indicadores como atalho de filtro', () => {
  it('está ligado quando todos os campos do atalho já valem', () => {
    expect(isFilterOn(filters({ kind: 'bug' }), { kind: 'bug' })).toBe(true);
    expect(isFilterOn(filters({ kind: 'task' }), { kind: 'bug' })).toBe(false);
    expect(isFilterOn(DEFAULT_FILTERS, { stale: true })).toBe(false);
  });

  it('desligar devolve só os campos do atalho ao padrão', () => {
    expect(clearing({ kind: 'bug' })).toEqual({ kind: null });
    expect(clearing({ stale: true })).toEqual({ stale: false });
  });
});

describe('facetsOf', () => {
  it('oferece só o que existe: prioridades na ordem de decisão, pessoas em ordem alfabética', () => {
    const facets = facetsOf([
      item({ priority: 'Low', assignees: ['rui', 'ana'] }),
      item({ key: 'APP-2', priority: 'High', assignees: ['ana'] })
    ]);
    expect(facets).toEqual({ priorities: ['high', 'low'], assignees: ['ana', 'rui'], hasUnassigned: false });
  });

  it('avisa quando há tarefa sem responsável', () => {
    expect(facetsOf([item({ assignees: [] })]).hasUnassigned).toBe(true);
  });
});

describe('só minhas', () => {
  it('só vale com a identidade que a fonte deu e casa pelo nome do responsável', () => {
    const mine = item({ assignees: ['Ana Souza'] });
    const other = item({ assignees: ['Bia Lima'] });
    const nobody = item({ assignees: [] });
    const on: TaskFilters = { ...DEFAULT_FILTERS, mine: true };

    expect(matchesFilters(mine, on, NOW, ['Ana Souza'])).toBe(true);
    expect(matchesFilters(other, on, NOW, ['Ana Souza'])).toBe(false);
    expect(matchesFilters(nobody, on, NOW, ['Ana Souza'])).toBe(false);
    // Sem identidade, o filtro ligado não esconde tudo: ele não se oferece, e sem a oferta nada o liga.
    expect(matchesFilters(mine, DEFAULT_FILTERS, NOW, [])).toBe(true);
  });
});
