import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback } from 'react';

import { readPullRequest, type PullRequestRef } from '../service/pull-request-api';

/** Lê o pull request ao abrir e de novo a pedido (`reload`), mantendo na tela o que já estava lido enquanto a nova leitura não chega. */
export function usePullRequest(client: EngineClient, ref: PullRequestRef) {
  const { projectId, number, integrationId, key, branch } = ref;
  const load = useCallback(
    () => readPullRequest(client, { projectId, number, integrationId, key, branch }),
    [client, projectId, number, integrationId, key, branch]
  );
  return useAsyncResource(load, { keepPrevious: true });
}
