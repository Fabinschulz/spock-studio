import { useCallback, useMemo } from 'react';
import { useSearchParams } from 'react-router';

import { readView, writeView, type FindingView } from '../domain/finding-view';

/**
 * Filtros, forma da lista e achado aberto, na URL: voltar para a tela (ou recarregá-la) devolve a mesma lista. Troca a entrada
 * do histórico em vez de empilhar uma por tecla digitada.
 */
export function useFindingView() {
  const [params, setParams] = useSearchParams();
  const view = useMemo(() => readView(params), [params]);
  const update = useCallback(
    (patch: Partial<FindingView>) =>
      setParams((current) => writeView({ ...readView(current), ...patch }), { replace: true }),
    [setParams]
  );
  return [view, update] as const;
}
