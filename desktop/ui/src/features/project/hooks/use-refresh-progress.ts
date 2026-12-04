import type { EngineClient } from '@/shared/api';
import type { KnowledgeRefreshStatus } from '@/shared/schema';
import { useCallback, useEffect, useRef, useState } from 'react';

import { readKnowledgeRefreshStatus } from '../service/project-api';

export type RefreshProgress = NonNullable<KnowledgeRefreshStatus['progress']>;

export const REFRESH_PROGRESS_INTERVAL_MS = 2000;

/**
 * A atualização do índice de um projeto grande leva minutos e roda no motor, fora de qualquer pedido da tela: quem abre
 * Conhecimento no meio dela precisa ver que ela está andando. Lê o estado ao montar e de novo a cada poucos segundos
 * enquanto houver progresso. `onFinished` é chamado quando uma atualização acompanhada termina.
 */
export function useRefreshProgress(client: EngineClient, projectId: string, onFinished: () => void) {
  const [progress, setProgress] = useState<RefreshProgress | null>(null);
  const [round, setRound] = useState(0);
  // Um retorno de chamada novo a cada renderização não pode recomeçar a consulta.
  const finished = useRef(onFinished);
  useEffect(() => {
    finished.current = onFinished;
  }, [onFinished]);

  useEffect(() => {
    let active = true;
    let timer: ReturnType<typeof setTimeout> | undefined;
    // Quem pediu para acompanhar já sabe que há uma atualização rodando: se ela acabou antes da primeira leitura, o término
    // ainda precisa ser avisado.
    let followed = round > 0;

    const read = async () => {
      let status: KnowledgeRefreshStatus;
      try {
        status = await readKnowledgeRefreshStatus(client, projectId);
      } catch {
        // O progresso é um extra da tela: sem ele, o resultado continua aparecendo na última conferência.
        if (active) setProgress(null);
        return;
      }
      if (!active) return;
      setProgress(status.progress);
      if (status.progress !== null) {
        followed = true;
        timer = setTimeout(() => void read(), REFRESH_PROGRESS_INTERVAL_MS);
      } else if (followed) {
        finished.current();
      }
    };

    void read();
    return () => {
      active = false;
      clearTimeout(timer);
    };
  }, [client, projectId, round]);

  const follow = useCallback(() => setRound((current) => current + 1), []);
  return { progress, follow };
}
