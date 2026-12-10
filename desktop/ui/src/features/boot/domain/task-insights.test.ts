import type { OpenWorkItem } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import {
  daysSinceUpdate,
  isStale,
  matchesFocus,
  priorityLevelOf,
  sameFocus,
  sortForDecision,
  summarizeTasks,
  taskKindOf,
  updatedAgo
} from './task-insights';

const NOW = new Date('2026-12-10T12:00:00Z');

const item = (over: Partial<OpenWorkItem> = {}): OpenWorkItem => ({
  source: 'jira',
  key: 'APP-1',
  title: 'Algo',
  type: 'Task',
  status: 'A fazer',
  statusCategory: 'todo',
  priority: null,
  url: '',
  updatedAt: '2026-12-09T12:00:00Z',
  assignees: ['ana'],
  ...over
});

describe('taskKindOf', () => {
  it.each([
    ['Bug', 'bug'],
    ['Defeito', 'bug'],
    ['Incidente', 'bug'],
    ['Story', 'feature'],
    ['História', 'feature'],
    ['New Feature', 'feature'],
    ['Melhoria', 'feature'],
    ['Task', 'task'],
    ['Tarefa', 'task'],
    ['Sub-task', 'task'],
    ['Epic', 'epic'],
    ['Épico', 'epic'],
    ['Sub-task de bug', 'bug'],
    ['Suporte', 'other'],
    ['', 'other']
  ])('%s vira %s', (type, kind) => {
    expect(taskKindOf(item({ type }))).toBe(kind);
  });
});

describe('priorityLevelOf', () => {
  it.each([
    ['Highest', 'critical'],
    ['Bloqueador', 'critical'],
    ['High', 'high'],
    ['Alta', 'high'],
    ['Medium', 'medium'],
    ['Média', 'medium'],
    ['Low', 'low'],
    ['Baixa', 'low'],
    ['Sem pressa', 'unknown'],
    [null, 'none'],
    ['  ', 'none']
  ])('%s vira %s', (priority, level) => {
    expect(priorityLevelOf(item({ priority }))).toBe(level);
  });
});

describe('idade da tarefa', () => {
  it('conta dias inteiros desde a última atualização', () => {
    expect(daysSinceUpdate(item({ updatedAt: '2026-12-10T08:00:00Z' }), NOW)).toBe(0);
    expect(daysSinceUpdate(item({ updatedAt: '2026-12-07T12:00:00Z' }), NOW)).toBe(3);
  });

  it('data ilegível não vira idade inventada, nem tarefa parada', () => {
    const broken = item({ updatedAt: 'ontem' });
    expect(daysSinceUpdate(broken, NOW)).toBeNull();
    expect(isStale(broken, NOW)).toBe(false);
  });

  it('parada é a que passou de 30 dias sem mudança', () => {
    expect(isStale(item({ updatedAt: '2026-11-10T12:00:00Z' }), NOW)).toBe(true);
    expect(isStale(item({ updatedAt: '2026-11-20T12:00:00Z' }), NOW)).toBe(false);
  });

  it('o texto fala de hoje, de 1 dia e de vários', () => {
    expect(updatedAgo(0)).toBe('atualizada hoje');
    expect(updatedAgo(1)).toBe('atualizada há 1 dia');
    expect(updatedAgo(12)).toBe('atualizada há 12 dias');
  });
});

describe('summarizeTasks', () => {
  const items = [
    item({ key: 'A-1', type: 'Bug', priority: 'High', assignees: [] }),
    item({ key: 'A-2', type: 'Bug', priority: 'Low' }),
    item({ key: 'A-3', type: 'Story', priority: 'Highest', updatedAt: '2026-10-01T12:00:00Z' }),
    item({ key: 'A-4', type: 'Task', assignees: [] })
  ];

  it('conta por tipo na ordem bug, funcionalidade, tarefa, e só o que existe', () => {
    expect(summarizeTasks(items, NOW).kinds).toEqual([
      { kind: 'bug', count: 2 },
      { kind: 'feature', count: 1 },
      { kind: 'task', count: 1 }
    ]);
  });

  it('conta prioridade alta, sem responsável e paradas', () => {
    expect(summarizeTasks(items, NOW)).toMatchObject({ total: 4, highPriority: 2, unassigned: 2, stale: 1 });
  });

  it('sem tarefas, tudo zero', () => {
    expect(summarizeTasks([], NOW)).toEqual({ total: 0, kinds: [], highPriority: 0, unassigned: 0, stale: 0 });
  });
});

describe('recorte do resumo', () => {
  const bug = item({ type: 'Bug', priority: 'High', assignees: [] });
  const task = item({ key: 'A-2', type: 'Task', updatedAt: '2026-10-01T12:00:00Z' });

  it('sem recorte, tudo passa', () => {
    expect(matchesFocus(bug, null, NOW)).toBe(true);
  });

  it('cada recorte deixa passar só o que conta', () => {
    expect(matchesFocus(bug, { by: 'kind', kind: 'bug' }, NOW)).toBe(true);
    expect(matchesFocus(task, { by: 'kind', kind: 'bug' }, NOW)).toBe(false);
    expect(matchesFocus(bug, { by: 'highPriority' }, NOW)).toBe(true);
    expect(matchesFocus(task, { by: 'highPriority' }, NOW)).toBe(false);
    expect(matchesFocus(bug, { by: 'unassigned' }, NOW)).toBe(true);
    expect(matchesFocus(task, { by: 'stale' }, NOW)).toBe(true);
  });

  it('compara recortes pelo tipo também', () => {
    expect(sameFocus({ by: 'kind', kind: 'bug' }, { by: 'kind', kind: 'bug' })).toBe(true);
    expect(sameFocus({ by: 'kind', kind: 'bug' }, { by: 'kind', kind: 'task' })).toBe(false);
    expect(sameFocus({ by: 'stale' }, { by: 'stale' })).toBe(true);
    expect(sameFocus(null, { by: 'stale' })).toBe(false);
    expect(sameFocus(null, null)).toBe(true);
  });
});

describe('sortForDecision', () => {
  it('prioridade mais alta primeiro, bug antes na mesma prioridade, e a ordem da fonte no empate', () => {
    const sorted = sortForDecision([
      item({ key: 'T-low', type: 'Task', priority: 'Low' }),
      item({ key: 'T-none-1', type: 'Task' }),
      item({ key: 'B-none', type: 'Bug' }),
      item({ key: 'S-high', type: 'Story', priority: 'High' }),
      item({ key: 'B-high', type: 'Bug', priority: 'High' }),
      item({ key: 'T-none-2', type: 'Task' })
    ]).map((entry) => entry.key);

    expect(sorted).toEqual(['B-high', 'S-high', 'T-low', 'B-none', 'T-none-1', 'T-none-2']);
  });

  it('não muda a lista de entrada', () => {
    const input = [item({ key: 'A', priority: 'Low' }), item({ key: 'B', priority: 'High' })];
    sortForDecision(input);
    expect(input.map((entry) => entry.key)).toEqual(['A', 'B']);
  });
});
