import type { ValueStore } from '@/shared/utils';
import { useCallback, useEffect, useState } from 'react';

/** O que a pessoa deixou aberto na lista de tarefas: o plano e a tarefa em prévia. A marcação das tarefas é outra memória. */
export interface TaskViewMemory {
  planOpen: boolean;
  /** Fonte e chave da tarefa aberta na prévia. */
  previewKey: string | null;
}

export const CLOSED_TASK_VIEW: TaskViewMemory = { planOpen: false, previewKey: null };

export interface TaskView extends TaskViewMemory {
  setPlanOpen: (open: boolean) => void;
  setPreviewKey: (key: string | null) => void;
}

/**
 * O plano aberto e a tarefa em prévia, com a memória de onde a pessoa estava: sair da Home e voltar encontra a lista como foi deixada.
 * Sem memória, o estado vale só enquanto a tela existe.
 */
export function useTaskView(memory?: Pick<ValueStore<TaskViewMemory>, 'get' | 'set'>): TaskView {
  const [view, setView] = useState<TaskViewMemory>(() => memory?.get() ?? CLOSED_TASK_VIEW);

  useEffect(() => {
    memory?.set(view);
  }, [view, memory]);

  const setPlanOpen = useCallback((planOpen: boolean) => setView((current) => ({ ...current, planOpen })), []);
  const setPreviewKey = useCallback(
    (previewKey: string | null) => setView((current) => ({ ...current, previewKey })),
    []
  );

  return { ...view, setPlanOpen, setPreviewKey };
}
