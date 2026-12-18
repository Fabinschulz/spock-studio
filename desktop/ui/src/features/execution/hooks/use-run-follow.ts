import { EngineError, engineRunSource, followRun, type EngineClient, type RunFollow } from '@/shared/api';
import { workflowSnapshotSchema, type WorkflowSnapshot } from '@/shared/schema';
import { useCallback, useEffect, useRef, useState } from 'react';

import { applyLive, fromSnapshot, type RunView } from '../domain/run-timeline';

const UNREADABLE = 'Não foi possível ler esta execução.';

/** O motivo que a pessoa consegue agir sobre; o texto do motor nunca traz caminho nem dado do projeto. */
export function unreadableReason(reason: unknown): string {
  if (!(reason instanceof EngineError)) return UNREADABLE;
  switch (reason.code) {
    case 'RUN_NOT_FOUND':
      return 'Esta execução não foi encontrada nos projetos autorizados neste app. Volte para Execuções e abra outra.';
    case 'PROJECT_NOT_AUTHORIZED':
      return 'O projeto desta execução não está autorizado neste app.';
    case 'INVALID_RESPONSE':
      return 'O motor respondeu num formato que esta tela não entende. Atualize o app e tente de novo.';
    default:
      return reason.message ? `${UNREADABLE} ${reason.message}` : UNREADABLE;
  }
}

/**
 * Acompanha uma execução pelo `followRun`, sem parar no fim: depois de uma aprovação a mesma execução continua. A ordem,
 * a lacuna de numeração e a escuta antes do primeiro retrato ficam com ele; aqui só se dobra o que chega na `RunView`.
 */
export function useRunFollow(client: EngineClient, runId: string) {
  const [view, setView] = useState<RunView | null>(null);
  const [error, setError] = useState<string | null>(null);
  // Tentar de novo depois de uma leitura que falhou recomeça o acompanhamento inteiro.
  const [attempt, setAttempt] = useState(0);
  const viewRef = useRef<RunView | null>(null);
  const follow = useRef<RunFollow<WorkflowSnapshot> | null>(null);

  const commit = useCallback((next: RunView) => {
    viewRef.current = next;
    setView(next);
  }, []);

  useEffect(() => {
    viewRef.current = null;
    let active = true;
    const current = followRun(
      engineRunSource(client, workflowSnapshotSchema),
      runId,
      {
        snapshot: (snapshot) => {
          if (active) commit(fromSnapshot(snapshot, viewRef.current ?? undefined));
        },
        event: (event) => {
          const shown = viewRef.current;
          if (!active || !shown) return;
          const next = applyLive(shown, event).view;
          if (next !== shown) commit(next);
        },
        lost: () => {
          if (active) setError('Alguns eventos não chegaram. Tente de novo para reler a execução.');
        },
        deaf: () => {
          if (active) setError('Não foi possível acompanhar os eventos desta execução.');
        }
      },
      { untilDone: false }
    );
    follow.current = current;
    // Sem `untilDone`, `done` só termina com erro: a leitura do retrato falhou.
    current.done.catch((reason: unknown) => {
      if (active) setError(unreadableReason(reason));
    });

    return () => {
      active = false;
      current.stop();
    };
  }, [attempt, client, commit, runId]);

  const refresh = useCallback(async () => {
    await follow.current?.refresh();
  }, []);

  const retry = useCallback(() => {
    setError(null);
    setAttempt((value) => value + 1);
  }, []);

  return { view, error, setError, refresh, retry };
}
