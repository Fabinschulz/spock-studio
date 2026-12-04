import type { EngineClient } from '@/shared/api';
import { useEffect } from 'react';

import { refreshKnowledge } from '../service/project-api';

/**
 * Ao abrir um projeto, o índice é conferido em segundo plano: sem isso ele só mudava quando um pedido de engenharia rodava,
 * e a busca respondia com o que tinha. A falha não interrompe ninguém; o estado aparece em Conhecimento.
 */
export function useIndexRefreshOnOpen(client: EngineClient, projectId: string | null) {
  useEffect(() => {
    if (projectId === null) return;
    refreshKnowledge(client, projectId).catch(() => undefined);
  }, [client, projectId]);
}
