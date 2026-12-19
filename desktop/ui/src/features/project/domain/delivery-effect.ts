import type { ContextDeliveryEffect } from '@/shared/schema';

type EffectGroup = ContextDeliveryEffect['withContext'];

export interface GroupOutcome {
  /** Execuções que já deram um resultado: concluídas, com ressalvas ou com falha. As abertas não entram na conta. */
  closed: number;
  withoutFailure: number;
  /** De 0 a 1; nulo sem nenhuma execução terminada. */
  rate: number | null;
}

export function groupOutcome(group: EffectGroup): GroupOutcome {
  const withoutFailure = group.completed + group.completedWithLimitations;
  const closed = withoutFailure + group.failed;
  return { closed, withoutFailure, rate: closed === 0 ? null : withoutFailure / closed };
}

export type EffectReading =
  | { kind: 'empty' }
  | { kind: 'few'; minimum: number; with: GroupOutcome; without: GroupOutcome }
  | { kind: 'comparable'; with: GroupOutcome; without: GroupOutcome };

/**
 * A proporção só aparece quando os dois grupos têm execuções terminadas o bastante; abaixo disso a tela mostra as contagens e diz quantas faltam,
 * em vez de uma porcentagem que parece mais firme do que é.
 */
export function readEffect(effect: ContextDeliveryEffect): EffectReading {
  if (effect.withContext.runs === 0) return { kind: 'empty' };
  const withContext = groupOutcome(effect.withContext);
  const without = groupOutcome(effect.withoutContext);
  const enough = withContext.closed >= effect.minimumClosedRuns && without.closed >= effect.minimumClosedRuns;
  return enough
    ? { kind: 'comparable', with: withContext, without }
    : { kind: 'few', minimum: effect.minimumClosedRuns, with: withContext, without };
}

/** O estado de cada execução que recebeu contexto, para o detalhe da entrega. */
export function runStates(effect: ContextDeliveryEffect | null): ReadonlyMap<string, string> {
  return new Map((effect?.runs ?? []).map((run) => [run.runId, run.state]));
}
