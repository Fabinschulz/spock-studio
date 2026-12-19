import analyzeFixture from '@contracts/fixtures/golden/planning-analyze.json';
import { describe, expect, it } from 'vitest';

import type { OpenWorkItem } from '@/shared/schema';
import { planningOutcomeResultSchema } from '@/shared/schema';

import { firstScheduleKey, firstScheduleWorkItem, scheduleKeys } from '../../domain/plan-handoff';

const content = planningOutcomeResultSchema.parse(analyzeFixture).plan.content;

const item = (key: string): OpenWorkItem => ({
  source: 'jira',
  key,
  title: `Tarefa ${key}`,
  type: 'Task',
  status: 'A fazer',
  statusCategory: 'todo',
  priority: null,
  url: 'https://example.test/' + key,
  updatedAt: '2026-12-09T12:00:00Z',
  assignees: []
});

describe('plan-handoff', () => {
  it('a 1ª chave vem do primeiro passo do cronograma do motor', () => {
    expect(firstScheduleKey(content)).toBe(content.schedule.steps[0]!.items[0]);
  });

  it('resolve a tarefa aberta da 1ª etapa na seleção', () => {
    const key = firstScheduleKey(content)!;
    expect(firstScheduleWorkItem(content, [item('ZZZ'), item(key)])).toEqual(item(key));
  });

  it('sem a chave na seleção, não inventa item', () => {
    expect(firstScheduleWorkItem(content, [item('ZZZ')])).toBeNull();
  });

  it('a ordem para acompanhar segue o cronograma e não repete tarefa', () => {
    const keys = scheduleKeys(content);
    expect(keys[0]).toBe(firstScheduleKey(content));
    expect(new Set(keys).size).toBe(keys.length);
    expect([...keys].sort()).toEqual([...new Set(content.selection)].sort());
  });

  it('sem cronograma nem fases, acompanha a seleção como veio', () => {
    expect(scheduleKeys({ ...content, schedule: { ...content.schedule, steps: [] }, phases: [] })).toEqual([
      ...new Set(content.selection)
    ]);
  });
});
