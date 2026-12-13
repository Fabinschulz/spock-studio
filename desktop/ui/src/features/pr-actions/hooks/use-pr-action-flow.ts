import { EngineError, errorMessage, type EngineClient } from '@/shared/api';
import type { PrProposal, PrResult } from '@/shared/schema';
import { useCallback, useEffect, useRef, useState } from 'react';

import { cancelAction, confirmAction, prepareAction, type PrPrepareInput } from '../service/pr-actions-api';

export type PrFlowPhase =
  | { kind: 'form' }
  | { kind: 'preparing' }
  | { kind: 'review'; proposal: PrProposal }
  | { kind: 'confirming'; proposal: PrProposal }
  | { kind: 'done'; result: PrResult }
  | { kind: 'failed'; message: string; code: string | null; proposal: PrProposal | null };

/**
 * As duas etapas de escrever no provedor: revisar (o motor devolve o que seria enviado e uma confirmação de uso único) e confirmar. Nada vai ao provedor
 * antes de `confirm`, e uma resposta atrasada de uma revisão antiga nunca substitui a atual.
 */
export function usePrActionFlow(client: EngineClient, projectId: string, onDone?: (result: PrResult) => void) {
  const [phase, setPhase] = useState<PrFlowPhase>({ kind: 'form' });
  const sequence = useRef(0);
  const open = useRef<string | null>(null);
  const mounted = useRef(true);

  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
    };
  }, []);

  const discard = useCallback(() => {
    const confirmationId = open.current;
    open.current = null;
    if (confirmationId) void cancelAction(client, projectId, confirmationId).catch(() => undefined);
  }, [client, projectId]);

  const prepare = useCallback(
    async (input: PrPrepareInput) => {
      const mine = ++sequence.current;
      setPhase({ kind: 'preparing' });
      try {
        const proposal = await prepareAction(client, projectId, input);
        if (!mounted.current || mine !== sequence.current) return;
        open.current = proposal.confirmationId;
        setPhase({ kind: 'review', proposal });
      } catch (error) {
        if (!mounted.current || mine !== sequence.current) return;
        open.current = null;
        setPhase({
          kind: 'failed',
          message: errorMessage(error, 'Não consegui revisar esta ação agora.'),
          code: error instanceof EngineError ? error.code : null,
          proposal: null
        });
      }
    },
    [client, projectId]
  );

  const confirm = useCallback(async () => {
    if (phase.kind !== 'review' || !phase.proposal.canConfirm) return;
    const { proposal } = phase;
    const mine = ++sequence.current;
    setPhase({ kind: 'confirming', proposal });
    try {
      const result = await confirmAction(client, projectId, proposal);
      open.current = null;
      if (!mounted.current || mine !== sequence.current) return;
      setPhase({ kind: 'done', result });
      onDone?.(result);
    } catch (error) {
      // O token pode ter sido gasto ou ter expirado: nunca se confirma de novo sem revisar.
      open.current = null;
      if (!mounted.current || mine !== sequence.current) return;
      setPhase({
        kind: 'failed',
        message: errorMessage(error, 'Não consegui concluir esta ação no provedor.'),
        code: error instanceof EngineError ? error.code : null,
        proposal
      });
    }
  }, [client, projectId, phase, onDone]);

  /** Fecha o diálogo: o que não foi confirmado é descartado e nada chegou ao provedor. */
  const close = useCallback(() => {
    sequence.current++;
    discard();
  }, [discard]);

  return { phase, prepare, confirm, close };
}
