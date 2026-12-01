import type { SelectedProject } from '@/features/project-selection';
import { errorMessage, type EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback, useMemo } from 'react';

import type { ReviewItem, ReviewSource, SourceState } from '../domain/review-item';
import { infrastructureReviewItems, modernizationReviewItems, runReviewItems } from '../domain/review-items';
import { readIacOperations, readModernizationPlan, readWaitingRuns } from '../service/review-api';

const FAILURE: Record<ReviewSource, string> = {
  runs: 'Não foi possível ler as execuções que esperam você.',
  modernization: 'Não foi possível ler o plano de modernização.',
  infrastructure: 'Não foi possível ler os planos de infraestrutura.'
};

export interface ReviewSourceView {
  state: SourceState;
  reload: () => void;
}

/**
 * Cada origem lê por conta própria. Sem `keepPrevious` de propósito: o plano de modernização é caro, e quem pede para
 * ler de novo precisa ver que o motor está lendo, em vez de achar que o clique não fez nada.
 */
function useSource(source: ReviewSource, load: () => Promise<ReviewItem[]>): ReviewSourceView {
  const resource = useAsyncResource(load);
  const { reload } = resource;

  return useMemo(() => {
    const state: SourceState =
      resource.status === 'error'
        ? { status: 'error', message: errorMessage(resource.error, FAILURE[source]) }
        : resource.status === 'ready'
          ? { status: 'ready', items: resource.value }
          : { status: 'loading' };
    return { state, reload };
  }, [resource, reload, source]);
}

const readNothing = (): Promise<ReviewItem[]> => Promise.resolve([]);

/**
 * As execuções valem para todos os projetos; o plano de modernização e a infraestrutura são do projeto aberto e só são
 * lidos com um aberto. Nada aqui roda em ciclo: ler de novo é sempre um pedido da pessoa.
 */
export function useReviewCenter(client: EngineClient, project: SelectedProject | null) {
  const projectId = project?.projectId ?? null;
  const displayName = project?.displayName ?? '';

  const loadRuns = useCallback(() => readWaitingRuns(client).then(runReviewItems), [client]);
  const loadModernization = useCallback(
    () =>
      projectId === null
        ? readNothing()
        : readModernizationPlan(client, projectId).then((plan) =>
            modernizationReviewItems(plan, { projectId, displayName })
          ),
    [client, projectId, displayName]
  );
  const loadInfrastructure = useCallback(
    () =>
      projectId === null
        ? readNothing()
        : readIacOperations(client, projectId).then((operations) =>
            infrastructureReviewItems(operations, { projectId, displayName })
          ),
    [client, projectId, displayName]
  );

  const runs = useSource('runs', loadRuns);
  const modernization = useSource('modernization', loadModernization);
  const infrastructure = useSource('infrastructure', loadInfrastructure);

  const { reload: reloadRuns } = runs;
  const { reload: reloadModernization } = modernization;
  const { reload: reloadInfrastructure } = infrastructure;
  const reloadAll = useCallback(() => {
    reloadRuns();
    reloadModernization();
    reloadInfrastructure();
  }, [reloadRuns, reloadModernization, reloadInfrastructure]);

  return { sources: { runs, modernization, infrastructure }, reloadAll };
}
