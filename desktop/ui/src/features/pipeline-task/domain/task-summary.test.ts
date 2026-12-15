import createFixture from '@contracts/fixtures/golden/pipeline-task-create.json';
import { describe, expect, it } from 'vitest';

import { pipelineTaskResultSchema, type PipelineTask } from '@/shared/schema/pipeline';

import { handoffRecordedIn, summarizeTask } from './task-summary';

const base = pipelineTaskResultSchema.parse(createFixture).task;

function withArtifact(
  task: PipelineTask,
  stepId: string,
  basis: 'observed' | 'declared',
  superseded = false
): PipelineTask {
  const step = task.steps.find((item) => item.id === stepId)!;
  return {
    ...task,
    artifacts: [
      ...task.artifacts,
      {
        id: `a${task.artifacts.length + 1}`,
        stepId,
        kind: step.output,
        hash: 'a'.repeat(64),
        ref: 'ref',
        basis,
        source: basis === 'observed' ? 'context_delivery' : 'declared',
        facts: {},
        registeredAt: '2026-01-01T00:00:00Z',
        registeredBy: basis === 'observed' ? 'engine' : 'agent',
        superseded
      }
    ]
  };
}

describe('summarizeTask', () => {
  it('uma tarefa recém-aberta não tem passo concluído nem registro: tudo sem registro', () => {
    const summary = summarizeTask(base);

    expect(summary.done).toBe(0);
    expect(summary.observed + summary.declared).toBe(0);
    expect(summary.rows.every((row) => row.feed === 'none')).toBe(true);
    expect(summary.total + base.steps.filter((step) => step.applicability === 'dismissed').length).toBe(16);
  });

  it('distingue o que o Spock viu do que o agente declarou, e ignora o artefato substituído', () => {
    let task = withArtifact(base, 'context', 'observed');
    task = withArtifact(task, 'feasibility', 'declared');
    task = withArtifact(task, 'tech_plan', 'declared', true);

    const summary = summarizeTask(task);

    expect(summary.rows.find((row) => row.id === 'context')?.feed).toBe('observed');
    expect(summary.rows.find((row) => row.id === 'feasibility')?.feed).toBe('declared');
    expect(summary.rows.find((row) => row.id === 'tech_plan')?.feed).toBe('none');
    expect([summary.observed, summary.declared]).toEqual([1, 1]);
  });

  it('o passo que o Spock não lê de lugar nenhum traz o motivo enquanto ninguém o registra, e só ele', () => {
    const summary = summarizeTask(base);
    const noSource = summary.rows.filter((row) => row.noSource !== null).map((row) => row.id);

    expect(noSource.sort()).toEqual(['feasibility', 'tech_plan']);
    expect(summary.rows.find((row) => row.id === 'feasibility')?.noSource).toMatch(/parecer do agente/);

    const declared = summarizeTask(withArtifact(base, 'feasibility', 'declared'));
    expect(declared.rows.find((row) => row.id === 'feasibility')?.noSource).toBeNull();
    const finished = summarizeTask({
      ...base,
      steps: base.steps.map((step) => (step.id === 'tech_plan' ? { ...step, state: 'done' as const } : step))
    });
    expect(finished.rows.find((row) => row.id === 'tech_plan')?.noSource).toBeNull();
  });

  it('passo dispensado não entra na conta do que falta', () => {
    const summary = summarizeTask(base);
    const dismissed = summary.rows.filter((row) => !row.applicable);

    expect(summary.pending).toBe(summary.total - summary.done - summary.skipped);
    for (const row of dismissed) expect(row.applicable).toBe(false);
  });
});

describe('handoffRecordedIn', () => {
  const handoff = (superseded: boolean): PipelineTask['artifacts'][number] => ({
    ...withArtifact(base, 'implementation', 'declared').artifacts[0]!,
    kind: 'agent_handoff',
    superseded
  });

  it('só vale o registro vigente de entrega ao agente', () => {
    expect(handoffRecordedIn(undefined)).toBe(false);
    expect(handoffRecordedIn(null)).toBe(false);
    expect(handoffRecordedIn(base)).toBe(false);
    expect(handoffRecordedIn({ ...base, artifacts: [handoff(false)] })).toBe(true);
    expect(handoffRecordedIn({ ...base, artifacts: [handoff(true)] })).toBe(false);
  });
});
