import { RUN_STATES, type RunSummary } from '@/shared/schema';

export const RUN_WINDOW_DAYS = 30;
const DAY_MS = 86_400_000;

export interface RunStateCount {
  state: string;
  count: number;
}

const startedMs = (run: RunSummary): number => Date.parse(run.startedAt);

/** A janela termina em `now`; uma data que não lê fica fora, em vez de entrar na conta por engano. */
export function runsInWindow(runs: readonly RunSummary[], now: number, days = RUN_WINDOW_DAYS): RunSummary[] {
  const since = now - days * DAY_MS;
  return runs.filter((run) => {
    const started = startedMs(run);
    return !Number.isNaN(started) && started >= since;
  });
}

/** Só os estados que aparecem, na ordem do ciclo de uma execução; um estado novo do motor entra depois, como veio. */
export function countByState(runs: readonly RunSummary[]): RunStateCount[] {
  const counts = new Map<string, number>();
  for (const run of runs) counts.set(run.state, (counts.get(run.state) ?? 0) + 1);
  const known = RUN_STATES.filter((state) => counts.has(state));
  const unknown = [...counts.keys()].filter((state) => !(RUN_STATES as readonly string[]).includes(state));
  return [...known, ...unknown].map((state) => ({ state, count: counts.get(state) ?? 0 }));
}

/** As mais novas primeiro; as sem data legível vão para o fim. */
export function newestRuns(runs: readonly RunSummary[], limit?: number): RunSummary[] {
  const rank = (run: RunSummary) => (Number.isNaN(startedMs(run)) ? Number.NEGATIVE_INFINITY : startedMs(run));
  const sorted = [...runs].sort((a, b) => rank(b) - rank(a));
  return limit === undefined ? sorted : sorted.slice(0, limit);
}
