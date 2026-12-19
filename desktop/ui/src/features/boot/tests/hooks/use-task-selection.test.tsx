import { act, renderHook } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import type { OpenWorkItem } from '@/shared/schema';
import { createValueStore } from '@/shared/utils';

import { useTaskSelection } from '../../hooks/use-task-selection';

const item = (key: string) => ({ source: 'jira', key }) as OpenWorkItem;
const ALL = [item('ESM-1'), item('ESM-2')];

describe('useTaskSelection com memória fora da tela', () => {
  it('as tarefas marcadas ficam guardadas e a lista que volta as encontra marcadas', () => {
    const memory = createValueStore<ReadonlySet<string>>(new Set());
    const first = renderHook(() => useTaskSelection(ALL, memory));

    act(() => first.result.current.toggle(ALL[1]!));
    expect([...memory.get()]).toEqual(['jira:ESM-2']);
    first.unmount();

    const second = renderHook(() => useTaskSelection(ALL, memory));
    expect(second.result.current.items.map((task) => task.key)).toEqual(['ESM-2']);
  });

  it('uma tarefa que saiu da lista deixa de contar, mesmo guardada', () => {
    const memory = createValueStore<ReadonlySet<string>>(new Set(['jira:ESM-1', 'jira:ESM-9']));
    const { result } = renderHook(() => useTaskSelection(ALL, memory));

    expect(result.current.items.map((task) => task.key)).toEqual(['ESM-1']);
  });

  it('sem memória, a seleção vale só enquanto a lista existir', () => {
    const { result } = renderHook(() => useTaskSelection(ALL));

    act(() => result.current.toggle(ALL[0]!));

    expect(result.current.items).toHaveLength(1);
  });
});
