import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback } from 'react';

import { readHarness } from '../service/project-api';

/**
 * O estado do Harness é lido uma vez na área de trabalho: a lista lateral diz quantos componentes pedem atenção e o painel
 * mostra o detalhe. "Conferir de novo" mantém o resultado anterior na tela até o novo chegar.
 */
export function useHarnessStatus(client: EngineClient, projectId: string) {
  return useAsyncResource(
    useCallback(() => readHarness(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
}

export type HarnessStatusResource = ReturnType<typeof useHarnessStatus>;
