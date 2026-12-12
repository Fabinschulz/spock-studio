import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import type { PreflightPurpose } from '@/shared/schema';
import { useCallback } from 'react';

import { readPreflight } from '../service/preflight-api';

/** Confere ao abrir e de novo a pedido (`reload`). `purposes` entra pela chave, para uma lista nova com o mesmo conteúdo não refazer a leitura. */
export function usePreflight(
  client: EngineClient,
  projectId: string,
  purposes: readonly PreflightPurpose[],
  key?: string | null
) {
  const purposeKey = purposes.join(',');
  const load = useCallback(
    () => readPreflight(client, { projectId, purposes: purposeKey.split(',') as PreflightPurpose[], key }),
    [client, projectId, purposeKey, key]
  );
  return useAsyncResource(load);
}
