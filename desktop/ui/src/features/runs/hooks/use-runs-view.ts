import { useCallback, useMemo } from 'react';
import { useSearchParams } from 'react-router';

import { readRunsView, withConsistentKind, writeRunsView, type RunsView } from '../domain/runs-view';

/**
 * Filtros, ordem e forma da lista, na URL: voltar de uma execução (ou recarregar a tela) devolve a mesma lista. Troca a
 * entrada do histórico em vez de empilhar uma por tecla digitada.
 */
export function useRunsView() {
  const [params, setParams] = useSearchParams();
  const view = useMemo(() => readRunsView(params), [params]);
  const update = useCallback(
    (patch: Partial<RunsView>) =>
      setParams((current) => writeRunsView(withConsistentKind({ ...readRunsView(current), ...patch })), {
        replace: true
      }),
    [setParams]
  );
  return [view, update] as const;
}
