import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback } from 'react';

import { getAttachmentInsight, listAttachments } from '../service/attachment-insights-api';

/** Lista os anexos do ticket ao abrir e de novo a pedido (`reload`); a lista antiga fica na tela enquanto a nova chega. */
export function useAttachmentList(client: EngineClient, projectId: string, taskKey: string) {
  const load = useCallback(() => listAttachments(client, { projectId, key: taskKey }), [client, projectId, taskKey]);
  return useAsyncResource(load, { keepPrevious: true });
}

/** A leitura completa de um anexo, carregada só quando a pessoa abre o detalhe. */
export function useAttachmentInsight(client: EngineClient, projectId: string, taskKey: string, attachmentId: string) {
  const load = useCallback(
    () => getAttachmentInsight(client, { projectId, key: taskKey, attachmentId }),
    [client, projectId, taskKey, attachmentId]
  );
  return useAsyncResource(load);
}
