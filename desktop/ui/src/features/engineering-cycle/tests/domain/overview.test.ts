import planFixture from '@contracts/fixtures/golden/planning-approve.json';
import { describe, expect, it } from 'vitest';

import { planningPlanResultSchema } from '@/shared/schema';
import { baseReadiness, baseTask, noDecisions } from '@/test/cycle-engine';

import { buildOverview, planPositionOf, plansToRead, type TaskDetail } from '../../domain/overview';

const { plan } = planningPlanResultSchema.parse(planFixture);
const planKey = `${plan.planId}:${plan.version}`;
const plans = new Map([[planKey, plan]]);
const linked = {
  ...baseTask,
  key: 'ABC-1',
  keys: ['ABC-1'],
  plan: { ...baseTask.plan!, planId: plan.planId, version: plan.version }
};

describe('planPositionOf', () => {
  it('sem plano ligado à tarefa, não há posição', () => {
    expect(planPositionOf({ ...baseTask, plan: null }, plans)).toBeNull();
  });

  it('com o plano ainda não lido, também não inventa posição', () => {
    expect(planPositionOf(linked, new Map())).toBeNull();
  });

  it('lê a classe, as dependências e o paralelismo do item da tarefa', () => {
    const position = planPositionOf(linked, plans)!;
    expect(position).toMatchObject({ planId: plan.planId, version: plan.version, classification: 'independent' });
    expect(position.parallel.allowed).toBe(true);
    expect(position.dependsOn).toEqual([]);
  });

  it('se a chave da tarefa não está no plano, não há posição', () => {
    expect(planPositionOf({ ...linked, keys: ['ZZZ-9'] }, plans)).toBeNull();
  });
});

describe('plansToRead', () => {
  it('lê cada versão de plano uma única vez, mesmo citada por várias tarefas', () => {
    expect(plansToRead([linked, { ...linked, taskId: 'outra' }, baseTask])).toEqual([
      { planId: plan.planId, version: plan.version }
    ]);
  });
});

describe('buildOverview', () => {
  const summary = (key: string, taskId: string) => ({
    taskId,
    key,
    kind: 'bugfix',
    risk: 'low',
    status: 'open' as const,
    currentStep: 'intake',
    branch: null,
    pullRequest: null,
    requiredDone: 1,
    requiredTotal: 9,
    updatedAt: baseTask.updatedAt
  });

  it('uma linha por tarefa, na ordem da lista, com a etapa atual e a posição no plano', () => {
    const details = new Map<string, TaskDetail>([
      ['t1', { task: linked, readiness: baseReadiness, iterations: noDecisions }]
    ]);
    const [row] = buildOverview([summary('ABC-1', 't1')], details, plans);
    expect(row!.stages).toHaveLength(7);
    expect(row!.current!.id).toBe('planning');
    expect(row!.plan).not.toBeNull();
  });

  it('a tarefa que não deu para ler fica sem etapas, e não com estados supostos', () => {
    const rows = buildOverview([summary('ABC-1', 't1'), summary('ABC-2', 't2')], new Map(), plans);
    expect(rows.map((row) => row.summary.key)).toEqual(['ABC-1', 'ABC-2']);
    expect(rows.every((row) => row.stages === null && row.current === null && row.plan === null)).toBe(true);
  });
});
