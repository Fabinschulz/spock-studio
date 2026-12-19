import type { RunItem } from '@/shared/schema';

/** Quantas execuções terminadas o gráfico exige: com menos, uma linha sugeriria uma tendência que os dados não sustentam. */
export const MIN_OUTCOME_RUNS = 10;

/** Quantas execuções, das mais recentes, o gráfico mostra. */
export const MAX_OUTCOME_POINTS = 60;

export type RunOutcome = 'completed' | 'limited' | 'failed';

/** Do pior ao melhor: é a altura do ponto no gráfico. */
export const OUTCOME_LEVEL: Record<RunOutcome, number> = { failed: 0, limited: 1, completed: 2 };

export const OUTCOME_LABEL: Record<RunOutcome, string> = {
  failed: 'Falhou',
  limited: 'Concluída com ressalvas',
  completed: 'Concluída'
};

export interface OutcomePoint {
  runId: string;
  outcome: RunOutcome;
  startedAt: string;
  kind: string;
}

function outcomeOf(run: Pick<RunItem, 'state' | 'interrupted'>): RunOutcome | null {
  if (run.interrupted) return null;
  if (run.state === 'completed') return 'completed';
  if (run.state === 'completed_with_limitations') return 'limited';
  if (run.state === 'failed') return 'failed';
  return null;
}

export type OutcomeReading =
  | { kind: 'none' }
  | { kind: 'few'; closed: number; missing: number; points: OutcomePoint[] }
  | { kind: 'chart'; closed: number; points: OutcomePoint[]; counts: Record<RunOutcome, number>; cut: number };

/**
 * O resultado de cada execução terminada, da mais antiga à mais nova. Só entram as que deram resultado (concluída, com ressalvas ou falha):
 * em andamento, esperando a pessoa, cancelada ou interrompida não é resultado. Nada é calculado além do que o motor registrou por execução.
 */
export function readOutcomes(runs: readonly RunItem[]): OutcomeReading {
  const points = runs
    .flatMap((run) => {
      const outcome = outcomeOf(run);
      const at = Date.parse(run.startedAt);
      return outcome === null || Number.isNaN(at)
        ? []
        : [{ at, point: { runId: run.runId, outcome, startedAt: run.startedAt, kind: run.kind } }];
    })
    .sort((a, b) => a.at - b.at || a.point.runId.localeCompare(b.point.runId))
    .map((entry) => entry.point);

  if (points.length === 0) return { kind: 'none' };
  if (points.length < MIN_OUTCOME_RUNS) {
    return { kind: 'few', closed: points.length, missing: MIN_OUTCOME_RUNS - points.length, points };
  }
  const shown = points.slice(-MAX_OUTCOME_POINTS);
  const counts: Record<RunOutcome, number> = { completed: 0, limited: 0, failed: 0 };
  for (const point of shown) counts[point.outcome] += 1;
  return { kind: 'chart', closed: shown.length, points: shown, counts, cut: points.length - shown.length };
}
