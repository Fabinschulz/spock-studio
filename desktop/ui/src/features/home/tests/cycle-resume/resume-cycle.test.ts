import { describe, expect, it } from 'vitest';

import type { PipelineTaskSummary } from '@/shared/schema';

import { cycleToReopen, REOPEN_WINDOW_MS, stillExists } from '../../cycle-resume/resume-cycle';

const NOW = Date.parse('2026-12-17T12:00:00Z');
const ago = (ms: number) => new Date(NOW - ms).toISOString();
const HOUR = 60 * 60 * 1000;

function task(key: string, overrides: Partial<PipelineTaskSummary> = {}): PipelineTaskSummary {
  return {
    taskId: `tsk-${key}`,
    key,
    kind: 'feature',
    risk: 'low',
    status: 'open',
    currentStep: 'implementation',
    branch: null,
    pullRequest: null,
    requiredDone: 1,
    requiredTotal: 9,
    updatedAt: ago(HOUR),
    ...overrides
  };
}

describe('cycleToReopen', () => {
  it('reabre a tarefa aberta mexida há menos tempo, só ela', () => {
    const reopened = cycleToReopen(
      [task('APP-1', { updatedAt: ago(5 * HOUR) }), task('APP-2', { updatedAt: ago(HOUR) })],
      {},
      NOW
    );

    expect(reopened).toEqual({ targets: [{ key: 'APP-2', blockedBy: null }], active: 'APP-2' });
  });

  it('tarefa concluída ou bloqueada não é "em andamento"', () => {
    expect(
      cycleToReopen([task('APP-1', { status: 'done' }), task('APP-2', { status: 'blocked' })], {}, NOW)
    ).toBeNull();
  });

  it('tarefa aberta parada há mais que a janela fica para a lista de tarefas', () => {
    expect(cycleToReopen([task('APP-1', { updatedAt: ago(REOPEN_WINDOW_MS + HOUR) })], {}, NOW)).toBeNull();
  });

  it('o que a pessoa fechou de propósito não volta sozinho', () => {
    const tasks = [task('APP-1'), task('APP-2', { updatedAt: ago(2 * HOUR) })];

    expect(cycleToReopen(tasks, { 'APP-1': NOW }, NOW)?.active).toBe('APP-2');
    expect(cycleToReopen(tasks, { 'APP-1': NOW, 'APP-2': NOW }, NOW)).toBeNull();
  });

  it('data ilegível não vale como recente', () => {
    expect(cycleToReopen([task('APP-1', { updatedAt: 'ontem' })], {}, NOW)).toBeNull();
  });

  it('sem tarefas, nada a reabrir', () => {
    expect(cycleToReopen([], {}, NOW)).toBeNull();
  });
});

describe('stillExists', () => {
  const followed = {
    targets: [
      { key: 'APP-1', blockedBy: null },
      { key: 'APP-2', blockedBy: 'Falta o plano.' }
    ],
    active: 'APP-1'
  };

  it('vale enquanto o motor conhece alguma tarefa do acompanhamento', () => {
    expect(stillExists(followed, [task('APP-2')])).toBe(true);
  });

  it('sem nenhuma delas, não há o que acompanhar', () => {
    expect(stillExists(followed, [task('OUTRA-9')])).toBe(false);
    expect(stillExists(followed, [])).toBe(false);
  });
});
