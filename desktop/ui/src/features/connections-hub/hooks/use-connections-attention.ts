import type { EngineClient } from '@/shared/api';
import { useEffect, useState } from 'react';

import { attentionCount } from '../domain/attention';
import { createHubApi } from '../service/hub-api';

/** Relê ao voltar à janela, no máximo a cada tanto: o estado de uma conexão não muda a cada minuto. */
export const ATTENTION_REFRESH_MS = 5 * 60_000;

/**
 * Quantas conexões precisam de atenção, ou 0 enquanto não se sabe (motor fora, leitura que falhou): o aviso da barra
 * de status só aparece com um número que a Visão geral também mostraria.
 */
export function useConnectionsAttention(client: EngineClient, enabled: boolean): number {
  const [count, setCount] = useState(0);

  useEffect(() => {
    if (!enabled) return;
    const api = createHubApi(client);
    let active = true;
    let lastRead = Number.NEGATIVE_INFINITY;

    const read = () => {
      // O instante é o do pedido: uma leitura que falha também espera o intervalo, em vez de insistir a cada foco.
      lastRead = Date.now();
      api.load().then(
        (snapshot) => {
          if (active) setCount(attentionCount(snapshot.sources, new Date()));
        },
        () => {
          if (active) setCount(0);
        }
      );
    };
    const onFocus = () => {
      if (Date.now() - lastRead >= ATTENTION_REFRESH_MS) read();
    };

    read();
    window.addEventListener('focus', onFocus);
    return () => {
      active = false;
      window.removeEventListener('focus', onFocus);
    };
  }, [client, enabled]);

  return enabled ? count : 0;
}
