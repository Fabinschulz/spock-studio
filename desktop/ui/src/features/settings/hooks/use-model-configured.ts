import type { EngineClient } from '@/shared/api';
import { useQuietRead } from '@/shared/hooks';
import { useMemo } from 'react';

import { createModelApi } from '../service/model-api';

/**
 * Se há modelo de IA configurado, perguntado só quando `enabled` (a tela às vezes só precisa da resposta no fim de uma
 * execução). Uma falha ao perguntar conta como "não": a ação de configurar é oferecida e a pessoa vê o estado real na tela de modelos.
 */
export function useModelConfigured(client: EngineClient, enabled = true): boolean | null {
  const load = useMemo(
    () =>
      enabled
        ? () =>
            createModelApi(client)
              .status()
              .then((status) => status.configured)
        : null,
    [client, enabled]
  );
  return useQuietRead(load, false);
}
