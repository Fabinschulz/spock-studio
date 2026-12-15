import type {
  SearchEvalRunSummary,
  SearchSummary,
  SearchTrace,
  SearchTraceResult,
  SearchTraceRound
} from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';

import { formatUnit, headlineAt } from './search-evals';
import { channelLabel, formatDay, formatMs, formatScore, resultChannels, type ChannelKey } from './search-executions';

/**
 * Os números que os gráficos da área Busca desenham. Tudo sai do registro: aqui só se soma, se ordena e se confere. Quando
 * uma conta não fecha com o que o rastro diz, a função devolve nulo e a tela não desenha, em vez de mostrar um gráfico que
 * o índice não sustenta.
 */

/**
 * Cores das séries, conferidas contra a superfície escura (`--color-surface`) com o validador de paleta: faixa de
 * luminosidade, separação para daltonismo entre vizinhas e contraste de 3:1. A cor é do canal, não da ordem: o canal
 * lexical é azul em todo gráfico desta área. O verde-água fica de fora por ser a cor da marca.
 */
export const CHART_COLOR = {
  lexical: '#338ced',
  symbol: '#e76624',
  coverage: '#9887ef',
  map: '#d28e05',
  whole: '#e24d8b',
  names: '#0aac23',
  /** Para o que não é de um canal só: totais, etapas depois da fusão, a curva de notas. */
  neutral: '#8f8f8f'
} as const;

/**
 * As três linhas da evolução dos Evals. Não são canais: reaproveitam três cores da paleta acima, que já passaram no
 * contraste e na separação entre vizinhas, e a tela as distingue também pelo traço e pela legenda.
 */
export const EVAL_COLOR = {
  recall: CHART_COLOR.lexical,
  hitRate: CHART_COLOR.symbol,
  mrr: CHART_COLOR.coverage
} as const;

export type ScorePartKey = 'lexical' | 'symbol' | 'coverage' | 'map' | 'whole' | 'names';

/** A ordem das parcelas na barra, na legenda e na tabela. */
export const SCORE_PART_ORDER: readonly ScorePartKey[] = ['lexical', 'symbol', 'coverage', 'map', 'whole', 'names'];

const SCORE_PART_LABEL: Record<ScorePartKey, string> = {
  lexical: 'Canal lexical',
  symbol: 'Canal de símbolos',
  coverage: 'Desempate por cobertura',
  map: 'Mapa estrutural',
  whole: 'Rodada da pergunta inteira',
  names: 'Rodada dos nomes de código'
};

export const scorePartLabel = (key: ScorePartKey): string => SCORE_PART_LABEL[key];

export type ScoreParts = Partial<Record<ScorePartKey, number>>;

// A nota final vem arredondada em 6 casas e as parcelas não: a soma pode diferir dela em até meia unidade da sexta casa.
const CLOSES = 0.000001;

const closes = (parts: ScoreParts, score: number): boolean =>
  Math.abs(Object.values(parts).reduce((sum, value) => sum + value, 0) - score) <= CLOSES;

const ROUND_PART: Record<string, ScorePartKey> = { whole: 'whole', names: 'names' };

/**
 * As parcelas que somam a nota final de um resultado, como o índice a calcula.
 *
 * - Entre canais: `(lexical + símbolos + desempate) × peso de teste × peso de comentário`, mais o ganho do mapa. O peso
 *   multiplica as três parcelas, então cada uma entra já multiplicada.
 * - Trecho que entrou pelo mapa: a nota inteira é do mapa.
 * - Entre rodadas: a parcela de RRF de cada rodada.
 *
 * Nulo quando as parcelas do rastro não somam a nota.
 */
export function scoreParts(result: SearchTraceResult): ScoreParts | null {
  const parts: ScoreParts = {};
  if (result.fusion === 'rounds') {
    for (const pass of result.passes) {
      const key = ROUND_PART[pass.round];
      if (key === undefined || pass.rrf === null) return null;
      parts[key] = (parts[key] ?? 0) + pass.rrf;
    }
  } else if (result.fusion === 'channels') {
    const [pass, ...others] = result.passes;
    if (pass === undefined || others.length > 0) return null;
    if (pass.relation !== null && 'injectedBy' in pass.relation) {
      parts.map = pass.score;
    } else {
      const weight = (pass.weights?.test ?? 1) * (pass.weights?.comment ?? 1);
      parts.lexical = (pass.lexical?.rrf ?? 0) * weight;
      parts.symbol = (pass.symbol?.rrf ?? 0) * weight;
      parts.coverage = (pass.coverage?.bonus ?? 0) * weight;
      parts.map = pass.relation?.gain ?? 0;
    }
  } else {
    return null;
  }
  return closes(parts, result.score) ? parts : null;
}

export interface ScoreRow {
  position: number;
  score: number;
  parts: ScoreParts;
}

export interface ScoreComposition {
  rows: ScoreRow[];
  /** As parcelas que valem mais que zero em algum resultado, na ordem fixa. */
  keys: ScorePartKey[];
  /** Resultados cujas parcelas não somam a nota: ficam fora do desenho e continuam no texto. */
  skipped: number[];
}

export function scoreComposition(results: readonly SearchTraceResult[]): ScoreComposition {
  const rows: ScoreRow[] = [];
  const skipped: number[] = [];
  for (const result of results) {
    const parts = scoreParts(result);
    if (parts === null) skipped.push(result.position);
    else rows.push({ position: result.position, score: result.score, parts });
  }
  const keys = SCORE_PART_ORDER.filter((key) => rows.some((row) => (row.parts[key] ?? 0) > 0));
  return { rows, keys, skipped };
}

export function compositionSummary({ rows, keys }: ScoreComposition): string {
  const top = rows[0];
  const parts = keys.map((key) => scorePartLabel(key).toLowerCase()).join(', ');
  return [
    `Composição da nota de ${plural(rows.length, 'resultado', 'resultados')}, em barras empilhadas.`,
    top ? `A nota do ${top.position}º resultado é ${formatScore(top.score)}.` : '',
    `Parcelas: ${parts}.`,
    'Os números estão na tabela abaixo.'
  ]
    .filter(Boolean)
    .join(' ');
}

const CHANNEL_ORDER: readonly ChannelKey[] = ['lexical', 'symbol', 'both', 'map'];

export interface ChannelCount {
  key: ChannelKey;
  label: string;
  count: number;
}

/** Quantos resultados vieram de cada canal. O que o rastro não informa só aparece quando existe. */
export function channelCounts(results: readonly SearchTraceResult[]): ChannelCount[] {
  const counts = new Map<ChannelKey, number>();
  for (const result of results) {
    const key = resultChannels(result);
    counts.set(key, (counts.get(key) ?? 0) + 1);
  }
  const keys: ChannelKey[] = counts.has('unknown') ? [...CHANNEL_ORDER, 'unknown'] : [...CHANNEL_ORDER];
  return keys.map((key) => ({ key, label: channelLabel(key), count: counts.get(key) ?? 0 }));
}

export interface FunnelStage {
  label: string;
  /** Candidatos que seguem vivos depois da etapa. */
  value: number;
  /** O que entrou ou saiu nesta etapa. */
  change?: string;
  tone: 'lexical' | 'symbol' | 'neutral';
}

/**
 * O funil de uma rodada: quantos candidatos seguem depois de cada etapa. Os dois canais entram lado a lado; da fusão em
 * diante é uma fila só. Nulo quando a conta do rastro não fecha (`fundidos + incluídos - eliminados` tem de dar
 * `devolvidos + fora do limite`).
 */
export function funnelStages(round: SearchTraceRound): FunnelStage[] | null {
  const { candidates, dropped, returned } = round;
  const pool = candidates.fused + candidates.injected;
  const afterStack = pool - dropped.technology;
  const afterCap = afterStack - dropped.perFile;
  if (afterCap < 0 || afterCap - dropped.beyondLimit !== returned) return null;
  return [
    { label: 'Achados pelo canal lexical', value: candidates.lexical, tone: 'lexical' },
    { label: 'Achados pelo canal de símbolos', value: candidates.symbol, tone: 'symbol' },
    { label: 'Distintos depois da fusão', value: candidates.fused, tone: 'neutral' },
    {
      label: 'Com os incluídos pelo mapa',
      value: pool,
      change: `entraram ${candidates.injected}`,
      tone: 'neutral'
    },
    {
      label: 'Depois do filtro de stack',
      value: afterStack,
      change: `saíram ${dropped.technology}`,
      tone: 'neutral'
    },
    {
      label: 'Depois do teto por arquivo',
      value: afterCap,
      change: `saíram ${dropped.perFile}`,
      tone: 'neutral'
    },
    {
      label: 'Devolvidos, dentro do limite',
      value: returned,
      change: `ficaram de fora ${dropped.beyondLimit}`,
      tone: 'neutral'
    }
  ];
}

export function funnelSummary(stages: readonly FunnelStage[]): string {
  const steps = stages.map((stage) => `${stage.label.toLowerCase()}: ${stage.value}`).join('; ');
  return `Funil da recuperação nesta rodada, em trechos. ${steps}. Os números estão na tabela abaixo.`;
}

export interface ScoreCurve {
  /** A nota de cada candidato, na ordem final. */
  scores: number[];
  /**
   * Quantos candidatos, do primeiro em diante, a seleção examinou até fechar o limite. Quem está depois ficou fora do
   * limite. Nulo quando o rastro não deixa calcular.
   */
  examined: number | null;
  returned: number;
  perFile: number;
}

/**
 * A curva de notas da busca. O corte não é a posição do limite pedido: o teto por arquivo tira candidatos no caminho, então
 * a seleção vai além dele. `examinados = devolvidos + eliminados pelo teto por arquivo`, na seleção que fechou a busca (a
 * fusão entre rodadas, quando houve; senão a rodada única).
 */
export function scoreCurve(trace: SearchTrace): ScoreCurve {
  const scores = trace.candidateScores;
  const [round, ...others] = trace.rounds;
  const flow = trace.merge
    ? { returned: trace.results.length, perFile: trace.merge.dropped.perFile }
    : round !== undefined && others.length === 0
      ? { returned: round.returned, perFile: round.dropped.perFile }
      : null;
  if (flow === null) return { scores, examined: null, returned: trace.results.length, perFile: 0 };
  const examined = flow.returned + flow.perFile;
  return { scores, examined: examined <= scores.length ? examined : null, ...flow };
}

export function curveSummary({ scores, examined, returned, perFile }: ScoreCurve): string {
  const first = scores[0];
  const last = scores.at(-1);
  return [
    `Curva de notas de ${plural(scores.length, 'candidato', 'candidatos')}, da maior para a menor.`,
    first !== undefined && last !== undefined
      ? `Vai de ${formatScore(first)} na 1ª posição a ${formatScore(last)} na ${scores.length}ª.`
      : '',
    examined === null
      ? ''
      : `O limite fechou na ${examined}ª posição: ${plural(returned, 'devolvido', 'devolvidos')}, ${perFile} fora pelo teto por arquivo.`,
    'Os números estão na tabela abaixo.'
  ]
    .filter(Boolean)
    .join(' ');
}

const DAY_MS = 86_400_000;

// O dia vem como texto, já no fuso de quem lê. O UTC aqui serve só para contar dias no calendário, sem deslocar nenhum.
const dayNumber = (day: string): number => {
  const [year, month, date] = day.split('-').map(Number);
  return year && month && date ? Date.UTC(year, month - 1, date) / DAY_MS : Number.NaN;
};

const dayText = (number: number): string => new Date(number * DAY_MS).toISOString().slice(0, 10);

export interface DaySeries {
  /** Todos os dias do primeiro ao último com busca, sem pular os vazios. */
  days: string[];
  executions: number[];
  noResult: number[];
  /** Nulo no dia sem busca que tenha consultado um índice: a linha fica interrompida, não vai a zero. */
  median: (number | null)[];
  p95: (number | null)[];
}

/**
 * As séries por dia do resumo, num calendário contínuo. Um dia sem registro entra com zero buscas, que é o que aconteceu
 * entre as buscas guardadas, e sem tempo, porque não há o que medir.
 */
export function daySeries(days: SearchSummary['days']): DaySeries {
  const known = new Map(days.map((day) => [dayNumber(day.day), day]));
  const numbers = [...known.keys()].filter((number) => !Number.isNaN(number));
  const series: DaySeries = { days: [], executions: [], noResult: [], median: [], p95: [] };
  if (numbers.length === 0) return series;
  const first = Math.min(...numbers);
  const last = Math.max(...numbers);
  for (let number = first; number <= last; number += 1) {
    const day = known.get(number);
    series.days.push(dayText(number));
    series.executions.push(day?.executions ?? 0);
    series.noResult.push(day?.noResult ?? 0);
    series.median.push(day?.durationMs?.median ?? null);
    series.p95.push(day?.durationMs?.p95 ?? null);
  }
  return series;
}

const span = (series: DaySeries): string =>
  `de ${formatDay(series.days[0] ?? '')} a ${formatDay(series.days.at(-1) ?? '')}`;

export function volumeSummary(series: DaySeries): string {
  const total = series.executions.reduce((sum, value) => sum + value, 0);
  const empty = series.noResult.reduce((sum, value) => sum + value, 0);
  return `Buscas por dia, ${span(series)}: ${plural(total, 'busca', 'buscas')}, ${empty} sem resultado. Os números estão na tabela "Por dia", abaixo.`;
}

export function durationSummary(series: DaySeries): string {
  const medians = series.median.filter((value) => value !== null);
  const p95s = series.p95.filter((value) => value !== null);
  if (medians.length === 0 || p95s.length === 0) return '';
  return `Tempo de execução por dia, ${span(series)}: a mediana do dia foi de ${formatMs(Math.min(...medians))} a ${formatMs(Math.max(...medians))}, e o percentil 95, de ${formatMs(Math.min(...p95s))} a ${formatMs(Math.max(...p95s))}. Os números estão na tabela "Por dia", abaixo.`;
}

/** Quantos dias têm tempo medido: com menos de dois não há linha para desenhar. */
export const measuredDays = (series: DaySeries): number => series.median.filter((value) => value !== null).length;

export interface EvalPoint {
  id: string;
  measuredAt: string;
  indexGeneration: string | null;
  /** Nulo na medição que não mediu este K: a linha quebra, não vai a zero. */
  recall: number | null;
  hitRate: number | null;
  mrr: number;
}

export interface EvalSeries {
  /** O K das duas médias por corte: o maior K da medição aberta, o mesmo que os cartões destacam. */
  k: number;
  questions: number;
  /** Da mais antiga para a mais recente. */
  points: EvalPoint[];
  /** Medições do mesmo gabarito que ficaram fora por terem outro limite de trechos ou outro filtro de stack. */
  excluded: number;
}

// Duas medições só se comparam quando o que mudou foi a busca: o mesmo gabarito, o mesmo limite de trechos por busca e o
// mesmo filtro de stack. O resto do que a medição guarda (o índice) é o que o gráfico mostra, sem atribuir causa.
const evalScope = (run: Pick<SearchEvalRunSummary, 'datasetHash' | 'limit' | 'stacks'>): string =>
  `${run.datasetHash}|${run.limit}|${[...run.stacks].sort().join(',')}`;

/**
 * A série das medições comparáveis com a aberta, em ordem de data. Médias de 0 a 1 de medições do mesmo gabarito: cada uma
 * já é a média das perguntas, então a série só põe uma depois da outra. Nada é recalculado nem suavizado.
 */
export function evalSeries(shown: SearchEvalRunSummary, runs: readonly SearchEvalRunSummary[]): EvalSeries | null {
  const headline = headlineAt(shown.summary);
  if (headline === null) return null;
  const everyone = [shown, ...runs.filter((run) => run.id !== shown.id)];
  const scope = evalScope(shown);
  const comparable = everyone.filter((run) => evalScope(run) === scope);
  const excluded = everyone.filter((run) => run.datasetHash === shown.datasetHash && evalScope(run) !== scope).length;
  const points = comparable
    .sort((a, b) => (a.measuredAt < b.measuredAt ? -1 : a.measuredAt > b.measuredAt ? 1 : a.id < b.id ? -1 : 1))
    .map((run): EvalPoint => {
      const at = run.summary.at.find((item) => item.k === headline.k);
      return {
        id: run.id,
        measuredAt: run.measuredAt,
        indexGeneration: run.indexGeneration,
        recall: at?.recall ?? null,
        hitRate: at?.hitRate ?? null,
        mrr: run.summary.mrr
      };
    });
  return { k: headline.k, questions: shown.summary.questions, points, excluded };
}

const range = (values: readonly (number | null)[]): string => {
  const first = values.find((value) => value !== null);
  const last = values.findLast((value) => value !== null);
  if (first === undefined || first === null || last === undefined || last === null) return 'sem medida';
  return first === last ? `ficou em ${formatUnit(first)}` : `foi de ${formatUnit(first)} para ${formatUnit(last)}`;
};

export function evalSeriesSummary(series: EvalSeries): string {
  const first = series.points[0];
  const last = series.points.at(-1);
  if (first === undefined || last === undefined) return '';
  return [
    `Evolução da qualidade da busca em ${plural(series.points.length, 'medição', 'medições')} do mesmo gabarito, de ${formatEngineDate(first.measuredAt)} a ${formatEngineDate(last.measuredAt)}.`,
    `Recall@${series.k} ${range(series.points.map((point) => point.recall))}, Hit Rate@${series.k} ${range(series.points.map((point) => point.hitRate))} e MRR ${range(series.points.map((point) => point.mrr))}.`,
    'Os números estão na tabela abaixo.'
  ].join(' ');
}

/** Dia, mês, hora e minuto: o que cabe no eixo. A data completa fica na dica e na tabela. */
const shortWhen = new Intl.DateTimeFormat('pt-BR', {
  day: '2-digit',
  month: '2-digit',
  hour: '2-digit',
  minute: '2-digit'
});

export function evalTickLabel(iso: string): string {
  const ms = Date.parse(iso);
  return Number.isNaN(ms) ? iso : shortWhen.format(ms).replace(',', '');
}

/** O peso de uma pergunta: variação menor que isso é o que uma única pergunta faz com a média. */
export const oneQuestionWeight = (series: EvalSeries): number => (series.questions > 0 ? 1 / series.questions : 0);
