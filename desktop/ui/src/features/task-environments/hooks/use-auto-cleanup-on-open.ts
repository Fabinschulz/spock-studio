import type { EngineClient } from '@/shared/api';
import { useEffect } from 'react';

import { runAutoCleanup } from '../service/auto-cleanup-api';

/**
 * Ao abrir o app, pede ao motor a limpeza automática. Desligada (o padrão) ou já feita no último dia, o motor não faz nada; ligada, só
 * sai o ambiente abandonado e seguro. Falha não incomoda ninguém: a próxima abertura tenta de novo.
 */
export function useAutoCleanupOnOpen(client: EngineClient, active: boolean) {
  useEffect(() => {
    if (!active) return;
    runAutoCleanup(client).catch(() => undefined);
  }, [client, active]);
}
