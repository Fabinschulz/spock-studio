import { act, renderHook } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { createValueStore } from '@/shared/utils';

import { CLOSED_TASK_VIEW, useTaskView, type TaskViewMemory } from '../../hooks/use-task-view';

describe('useTaskView com memória fora da tela', () => {
  it('o plano aberto e a tarefa em prévia ficam guardados e a lista que volta os encontra', () => {
    const memory = createValueStore<TaskViewMemory>(CLOSED_TASK_VIEW);
    const first = renderHook(() => useTaskView(memory));

    act(() => {
      first.result.current.setPreviewKey('jira:ESM-2');
      first.result.current.setPlanOpen(true);
    });
    expect(memory.get()).toEqual({ planOpen: true, previewKey: 'jira:ESM-2' });
    first.unmount();

    const second = renderHook(() => useTaskView(memory));
    expect(second.result.current.planOpen).toBe(true);
    expect(second.result.current.previewKey).toBe('jira:ESM-2');
  });

  it('fechar a prévia guarda o fechamento, sem mexer no plano', () => {
    const memory = createValueStore<TaskViewMemory>({ planOpen: true, previewKey: 'jira:ESM-1' });
    const { result } = renderHook(() => useTaskView(memory));

    act(() => result.current.setPreviewKey(null));

    expect(memory.get()).toEqual({ planOpen: true, previewKey: null });
  });

  it('sem memória, começa fechado e vale só enquanto a lista existir', () => {
    const { result } = renderHook(() => useTaskView());

    expect(result.current.planOpen).toBe(false);
    expect(result.current.previewKey).toBeNull();

    act(() => result.current.setPlanOpen(true));

    expect(result.current.planOpen).toBe(true);
  });
});
