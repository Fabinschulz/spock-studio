import { errorMessage, type EngineClient } from '@/shared/api';
import type { CleanupPlan } from '@/shared/schema';
import { useCallback, useEffect, useState } from 'react';

import {
  DEFAULT_IDLE_DAYS,
  EMPTY_SELECTION,
  allSelected,
  describeOutcome,
  pruneSelection,
  selectAll,
  toggleItem,
  type ItemKind,
  type OutcomeView,
  type Selection
} from '../domain/environment-cleanup';
import { applyCleanup, planCleanup } from '../service/environment-cleanup-api';

/**
 * `planning`: lendo (a primeira vez ou depois de limpar); `ready`: a lista na tela, para marcar; `confirming`: a pessoa pediu para
 * limpar e vê o que será apagado; `cleaning`: o motor está apagando.
 */
export type CleanupPhase = 'planning' | 'ready' | 'confirming' | 'cleaning';

interface Reading {
  /** Qual leitura é: muda com a idade mínima e a cada pedido de reler, e é assim que se sabe que a da tela ficou velha. */
  key: string;
  plan: CleanupPlan | null;
  error: string | null;
}

/**
 * A limpeza dos ambientes abandonados. Abrir só planeja (`repo.cleanup` sem `apply` não altera nada); apagar exige marcar, pedir e
 * confirmar. Depois de limpar, o plano é lido de novo, porque o que saiu (ou mudou) já não é o que estava na tela.
 */
export function useEnvironmentCleanup(client: EngineClient) {
  const [minIdleDays, setMinIdleDays] = useState(DEFAULT_IDLE_DAYS);
  const [reads, setReads] = useState(0);
  const [reading, setReading] = useState<Reading | null>(null);
  const [step, setStep] = useState<'idle' | 'confirming' | 'cleaning'>('idle');
  const [selection, setSelection] = useState<Selection>(EMPTY_SELECTION);
  const [result, setResult] = useState<OutcomeView | null>(null);
  const [cleanError, setCleanError] = useState<string | null>(null);

  const key = `${minIdleDays}:${reads}`;
  const planning = reading?.key !== key;

  useEffect(() => {
    let active = true;
    planCleanup(client, minIdleDays).then(
      (plan) => {
        if (!active) return;
        setReading({ key, plan, error: null });
        setSelection((current) => pruneSelection(current, plan));
      },
      (cause) => {
        if (!active) return;
        // Um plano que não foi relido já não é confiável: some da tela em vez de ficar com o que pode ter mudado.
        setReading({ key, plan: null, error: errorMessage(cause, 'Não consegui procurar os ambientes agora.') });
        setSelection(EMPTY_SELECTION);
      }
    );
    return () => {
      active = false;
    };
  }, [client, minIdleDays, key]);

  const plan = reading?.plan ?? null;
  const phase: CleanupPhase = planning ? 'planning' : step === 'idle' ? 'ready' : step;

  const retry = useCallback(() => setReads((count) => count + 1), []);

  const changeIdleDays = useCallback((days: number) => {
    setResult(null);
    setCleanError(null);
    setMinIdleDays(days);
  }, []);

  const toggle = useCallback((kind: ItemKind, id: string) => {
    setResult(null);
    setSelection((current) => toggleItem(current, kind, id));
  }, []);

  const toggleAll = useCallback(() => {
    if (!plan) return;
    setResult(null);
    setSelection((current) => (allSelected(current, plan) ? EMPTY_SELECTION : selectAll(plan)));
  }, [plan]);

  const requestCleanup = useCallback(() => setStep('confirming'), []);
  const cancelCleanup = useCallback(() => setStep('idle'), []);

  const confirmCleanup = useCallback(async () => {
    if (!plan) return;
    setStep('cleaning');
    setResult(null);
    setCleanError(null);
    try {
      // A idade é a do plano que a pessoa viu: é com ela que o motor confere de novo cada item.
      const outcome = await applyCleanup(
        client,
        { workspaces: [...selection.workspaces], clones: [...selection.clones] },
        plan.minIdleDays
      );
      setResult(describeOutcome(outcome, plan));
    } catch (cause) {
      setCleanError(errorMessage(cause, 'Não foi possível limpar agora.'));
    }
    // Com sucesso ou não, o que saiu muda a lista; ler de novo mostra o que realmente ficou.
    setSelection(EMPTY_SELECTION);
    setStep('idle');
    setReads((count) => count + 1);
  }, [client, plan, selection]);

  return {
    phase,
    plan,
    readError: planning ? null : (reading?.error ?? null),
    selection,
    result,
    cleanError,
    minIdleDays,
    changeIdleDays,
    toggle,
    toggleAll,
    requestCleanup,
    cancelCleanup,
    confirmCleanup,
    retry
  };
}
