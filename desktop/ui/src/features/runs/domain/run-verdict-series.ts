import type { RunItem } from '@/shared/schema';

import { MIN_OUTCOME_RUNS } from './run-outcomes';

/**
 * A série de veredito de UMA fonte por vez. As duas fontes têm réguas diferentes e nunca se misturam num eixo só: a
 * revisão de código vai de reprovada a aprovada; a avaliação por modelo só tem abaixo do mínimo e atingiu o mínimo.
 */
export type VerdictSource = 'code_review' | 'judge';

export const VERDICT_SOURCES: readonly VerdictSource[] = ['code_review', 'judge'];

export const SOURCE_NAME: Record<VerdictSource, string> = {
  code_review: 'Revisão de código',
  judge: 'Avaliação por modelo'
};

/** Qual tipo de execução gera cada fonte, para dizer a quem olha por que algumas execuções ficam de fora. */
export const SOURCE_KIND_NAME: Record<VerdictSource, string> = {
  code_review: 'execuções de aplicar mudanças',
  judge: 'execuções de workflow'
};

export interface VerdictLevel {
  status: string;
  label: string;
  /** 1 é o pior da régua da fonte. A altura só ordena: a distância entre dois níveis não mede nada. */
  level: number;
}

/**
 * Só o que é veredito entra na linha. "Não rodou" não é veredito (a fonte não olhou), então fica fora dela e é contado à
 * parte, como "sem veredito" e "não se aplica".
 */
export const LEVELS: Record<VerdictSource, readonly VerdictLevel[]> = {
  code_review: [
    { status: 'rejected', label: 'Reprovada', level: 1 },
    { status: 'inconclusive', label: 'Inconclusiva', level: 2 },
    { status: 'approved_with_warnings', label: 'Aprovada com ressalvas', level: 3 },
    { status: 'approved', label: 'Aprovada', level: 4 }
  ],
  judge: [
    { status: 'below_minimum', label: 'Abaixo do mínimo', level: 1 },
    { status: 'passed', label: 'Atingiu o mínimo', level: 2 }
  ]
};

export interface VerdictPoint {
  runId: string;
  startedAt: string;
  kind: string;
  label: string;
  level: number;
}

/** Como as execuções lidas se dividem, para a legenda e a tabela: cada uma cai em exatamente um destes grupos. */
export interface VerdictCounts {
  /** Com veredito desta fonte: entram na linha e no mínimo. */
  withVerdict: number;
  /** A fonte existe para o tipo, mas não rodou nesta execução. */
  notRun: number;
  /** A fonte existe para o tipo, mas esta execução não guardou veredito. */
  none: number;
  /** Tipo que só tem a outra fonte (apply na série do juiz, workflow na da revisão). */
  otherSource: number;
  /** Tipo que nunca tem veredito. */
  notApplicable: number;
  /** O motor não informou o campo. */
  noData: number;
}

export type VerdictReading =
  | { kind: 'none'; source: VerdictSource; counts: VerdictCounts; read: number }
  | { kind: 'few'; source: VerdictSource; counts: VerdictCounts; read: number; missing: number; points: VerdictPoint[] }
  | { kind: 'chart'; source: VerdictSource; counts: VerdictCounts; read: number; points: VerdictPoint[] };

const levelOf = (source: VerdictSource, status: string): VerdictLevel | undefined =>
  LEVELS[source].find((item) => item.status === status);

/**
 * Lê o veredito de uma fonte nas execuções já carregadas (a agregação por período do motor, `run.outcomes`, não traz
 * veredito). O mínimo de {@link MIN_OUTCOME_RUNS} conta só execuções COM veredito desta fonte: as sem veredito não sustentam
 * tendência nenhuma. Nada é calculado além da ordem: nenhuma taxa, média ou nota.
 */
export function readVerdictSeries(runs: readonly RunItem[], source: VerdictSource): VerdictReading {
  const counts: VerdictCounts = { withVerdict: 0, notRun: 0, none: 0, otherSource: 0, notApplicable: 0, noData: 0 };
  const points: VerdictPoint[] = [];

  for (const run of runs) {
    const verdict = run.verdict;
    if (verdict === undefined) counts.noData += 1;
    else if (verdict === null) counts.notApplicable += 1;
    else if (verdict.source !== source) counts.otherSource += 1;
    else if (verdict.status === 'none') counts.none += 1;
    else if (verdict.status === 'not_run') counts.notRun += 1;
    else {
      const level = levelOf(source, verdict.status);
      // Um status que o motor criou depois desta tela não tem lugar na régua: conta como sem veredito, nunca como um nível inventado.
      if (level === undefined) {
        counts.none += 1;
        continue;
      }
      counts.withVerdict += 1;
      points.push({
        runId: run.runId,
        startedAt: run.startedAt,
        kind: run.kind,
        label: level.label,
        level: level.level
      });
    }
  }

  points.sort((a, b) => Date.parse(a.startedAt) - Date.parse(b.startedAt) || a.runId.localeCompare(b.runId));
  const base = { source, counts, read: runs.length };
  if (counts.withVerdict === 0) return { kind: 'none', ...base };
  if (counts.withVerdict < MIN_OUTCOME_RUNS) {
    return { kind: 'few', ...base, missing: MIN_OUTCOME_RUNS - counts.withVerdict, points };
  }
  return { kind: 'chart', ...base, points };
}
