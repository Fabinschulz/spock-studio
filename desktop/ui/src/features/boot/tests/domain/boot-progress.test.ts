import { describe, expect, it } from 'vitest';

import type { BootProgressEvent } from '@/shared/schema';

import { applyProgress, EMPTY_PROGRESS, progressLabel } from '../../domain/boot-progress';

const step = (id: string, status: string, title = id) => ({ id, title, kind: 'check', status, summary: '' });

const plan = (...ids: string[]) =>
  ({ type: 'boot.plan', data: { bootId: 'b', steps: ids.map((id) => step(id, 'pending')) } }) as BootProgressEvent;
const stepEvent = (id: string, status: string) =>
  ({ type: 'boot.step', data: { bootId: 'b', ...step(id, status) } }) as BootProgressEvent;
const state = (value: string) =>
  ({ type: 'boot.state', data: { bootId: 'b', state: value, stepId: null, note: '' } }) as BootProgressEvent;

describe('applyProgress', () => {
  it('o plano traz os passos, e cada passo muda só quando o motor diz', () => {
    let progress = applyProgress(EMPTY_PROGRESS, plan('context', 'overview'));
    progress = applyProgress(progress, stepEvent('context', 'running'));

    expect(progress.steps.map((s) => [s.id, s.status])).toEqual([
      ['context', 'running'],
      ['overview', 'pending']
    ]);
  });

  it('um passo que o plano não trazia entra no fim, sem tirar os outros', () => {
    const progress = applyProgress(applyProgress(EMPTY_PROGRESS, plan('a')), stepEvent('b', 'running'));

    expect(progress.steps.map((s) => s.id)).toEqual(['a', 'b']);
  });

  it('as fases vêm dos estados gravados; os outros estados não mudam a fase', () => {
    expect(applyProgress(EMPTY_PROGRESS, state('interpreting')).phase).toBe('interpreting');
    expect(applyProgress(EMPTY_PROGRESS, state('executing')).phase).toBe('executing');
    expect(applyProgress(EMPTY_PROGRESS, state('created')).phase).toBeNull();
    expect(applyProgress({ ...EMPTY_PROGRESS, phase: 'executing' }, state('completed')).phase).toBe('executing');
  });

  it('não altera o andamento anterior', () => {
    const before = applyProgress(EMPTY_PROGRESS, plan('a'));
    applyProgress(before, stepEvent('a', 'completed'));

    expect(before.steps[0]!.status).toBe('pending');
  });
});

describe('progressLabel', () => {
  it('sem fase confirmada usa a frase do início', () => {
    expect(progressLabel(EMPTY_PROGRESS, 'Entendendo o pedido…')).toBe('Entendendo o pedido…');
  });

  it('com fase confirmada diz o que o motor está fazendo', () => {
    expect(progressLabel({ phase: 'planned', steps: [] }, 'x')).toBe('Montando o plano…');
  });
});
