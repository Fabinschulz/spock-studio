import type { OpenWorkItem } from '@/shared/schema';
import type { ValueStore } from '@/shared/utils';
import { useCallback, useEffect, useMemo, useState } from 'react';

import { taskKeyOf } from '../domain/open-items';

export interface TaskSelection {
  /** Só as tarefas que ainda estão na lista: uma que saiu (removida, concluída no Jira) deixa de contar sozinha. */
  items: OpenWorkItem[];
  has: (item: OpenWorkItem) => boolean;
  toggle: (item: OpenWorkItem) => void;
  /** Marca todas as da lista dada, sem desmarcar as que já estavam marcadas fora dela. */
  addAll: (items: readonly OpenWorkItem[]) => void;
  /** Desmarca todas as da lista dada. */
  removeAll: (items: readonly OpenWorkItem[]) => void;
  remove: (key: string) => void;
  clear: () => void;
}

/**
 * A seleção para o plano, por fonte e chave. Ela é independente da tarefa aberta na prévia e do filtro: filtrar, ordenar ou abrir o
 * detalhe de uma tarefa nunca marca nem desmarca nada.
 */
export function useTaskSelection(
  all: readonly OpenWorkItem[],
  /** Onde a seleção sobrevive à saída da tela: voltar à lista a encontra como estava. */
  memory?: Pick<ValueStore<ReadonlySet<string>>, 'get' | 'set'>
): TaskSelection {
  const [chosen, setChosen] = useState<ReadonlySet<string>>(() => new Set(memory?.get()));

  useEffect(() => {
    memory?.set(chosen);
  }, [chosen, memory]);

  const items = useMemo(() => all.filter((item) => chosen.has(taskKeyOf(item))), [all, chosen]);

  const toggle = useCallback((item: OpenWorkItem) => {
    const id = taskKeyOf(item);
    setChosen((current) => {
      const next = new Set(current);
      if (!next.delete(id)) next.add(id);
      return next;
    });
  }, []);

  const addAll = useCallback((list: readonly OpenWorkItem[]) => {
    setChosen((current) => new Set([...current, ...list.map(taskKeyOf)]));
  }, []);

  const removeAll = useCallback((list: readonly OpenWorkItem[]) => {
    const ids = new Set(list.map(taskKeyOf));
    setChosen((current) => new Set([...current].filter((id) => !ids.has(id))));
  }, []);

  const remove = useCallback(
    (key: string) => {
      const ids = all.filter((item) => item.key === key).map(taskKeyOf);
      setChosen((current) => new Set([...current].filter((id) => !ids.includes(id))));
    },
    [all]
  );

  const clear = useCallback(() => setChosen(new Set()), []);

  return { items, has: (item) => chosen.has(taskKeyOf(item)), toggle, addAll, removeAll, remove, clear };
}
