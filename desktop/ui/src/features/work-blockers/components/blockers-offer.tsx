import { errorMessage, type EngineClient } from '@/shared/api';
import { ErrorState, SkeletonList, SurfaceCard } from '@/shared/components/ui';
import { RefreshButton } from '@/shared/components/ui/molecules';

import { useBlockers } from '../hooks/use-blockers';
import { BlockersMatrix } from './blockers-matrix';

/**
 * A matriz de bloqueantes dentro da vez do Spock. Relê no motor (leitura local, só leitura) em vez de repetir o que o modelo escreveu:
 * o que está na tela é o que o motor lê agora, com a evidência de cada item.
 */
export function BlockersOffer({ client, projectId }: { client: EngineClient; projectId: string }) {
  const resource = useBlockers(client, projectId);
  return (
    <SurfaceCard as="section" aria-label="Bloqueantes e pendências">
      {resource.status === 'ready' ? (
        <RefreshButton label="Ler de novo" busy={resource.refreshing} busyLabel="Lendo…" onClick={resource.reload} />
      ) : null}
      {resource.status === 'loading' ? <SkeletonList label="Lendo bloqueantes no projeto…" /> : null}
      {resource.status === 'error' ? (
        <ErrorState onRetry={resource.reload}>
          {errorMessage(resource.error, 'Não consegui investigar os bloqueantes.')}
        </ErrorState>
      ) : null}
      {resource.status === 'ready' ? <BlockersMatrix report={resource.value} /> : null}
    </SurfaceCard>
  );
}
