import type { DecisionSummary, HarnessRevisions, KnowledgeSeries, KnowledgeView, SharedView } from '@/shared/schema';

import { count } from '../knowledge-text';
import type { BrainCategory } from './brain-model';

/**
 * A vista Evolução: commits por mês e marcos registrados no mesmo eixo. Só conta e posiciona; não dá nota, ranking de pessoas nem previsão.
 * O módulo mais ativo é só quem tem mais commits no período, e o tamanho do nó no mapa continua sendo o grau.
 */

export type MilestoneKind = 'knowledge' | 'decision' | 'shared' | 'harness';

export const MILESTONE_KINDS: readonly MilestoneKind[] = ['knowledge', 'decision', 'shared', 'harness'];

export const MILESTONE_LABEL: Record<MilestoneKind, string> = {
  knowledge: 'Conhecimento aprovado',
  decision: 'Decisões',
  shared: 'Promoções à biblioteca',
  harness: 'Revisões do Harness'
};

/** A categoria do mapa que cada marco representa: o filtro de categorias vale para os dois. */
const MILESTONE_CATEGORY: Record<MilestoneKind, BrainCategory> = {
  knowledge: 'knowledge',
  decision: 'decision',
  shared: 'shared',
  harness: 'harness'
};

/** O aviso que acompanha os marcos: o registro guarda uma data só, a da última decisão. */
export const MILESTONE_WARNING =
  'Cada marco usa a única data que o registro guarda. Um conhecimento aprovado em agosto e invalidado em outubro aparece em outubro, com o estado atual.';

export interface Milestone {
  kind: MilestoneKind;
  month: string;
}

export interface SeriesSources {
  series: KnowledgeSeries | null;
  registry: readonly KnowledgeView[];
  shared: readonly SharedView[];
  decisions: readonly DecisionSummary[];
  revisions: HarnessRevisions | null;
}

export interface Period {
  /** Mês inicial (aaaa-mm); nulo é "desde o primeiro". */
  from: string | null;
  /** Mês final (aaaa-mm); nulo é "até o último". */
  to: string | null;
}

export const WHOLE_PERIOD: Period = { from: null, to: null };

/** Um eixo mais longo que isso não cabe na tela: fica com os meses mais recentes e diz quantos marcos ficaram de fora. */
export const MAX_AXIS_MONTHS = 120;
/** Quantos módulos a vista lista: os de mais commits no período. */
export const MAX_MODULES = 12;

const MONTH = /^\d{4}-(0[1-9]|1[0-2])$/;

/** O mês (aaaa-mm, em UTC como os commits) de uma data do registro; nulo quando a data não existe ou não é uma data. */
export function monthOf(value: string | null | undefined): string | null {
  if (!value) return null;
  const at = Date.parse(value);
  return Number.isNaN(at) ? null : new Date(at).toISOString().slice(0, 7);
}

const next = (month: string) => {
  const [year, number] = [Number(month.slice(0, 4)), Number(month.slice(5, 7))];
  return number === 12 ? `${year + 1}-01` : `${year}-${String(number + 1).padStart(2, '0')}`;
};

/** Todos os meses de `from` a `to`, inclusive; mês sem commit entra com a sua posição, nunca some do eixo. */
export function monthsBetween(from: string, to: string): string[] {
  if (!MONTH.test(from) || !MONTH.test(to) || from > to) return [];
  const months: string[] = [];
  for (let month = from; month <= to && months.length < 10_000; month = next(month)) months.push(month);
  return months;
}

/** O que o registro, a biblioteca, as decisões e as revisões do Harness dizem de quando algo aconteceu: um instante por registro. */
export function milestonesOf(sources: Omit<SeriesSources, 'series'>): Milestone[] {
  const found: Milestone[] = [];
  const add = (kind: MilestoneKind, date: string | null | undefined) => {
    const month = monthOf(date);
    if (month !== null) found.push({ kind, month });
  };
  for (const entry of sources.registry) if (entry.state === 'valid') add('knowledge', entry.decidedAt);
  for (const decision of sources.decisions) add('decision', decision.recordedAt);
  for (const entry of sources.shared) if (entry.demotedAt === null) add('shared', entry.promotedAt);
  for (const revision of sources.revisions?.revisions ?? []) add('harness', revision.at);
  return found;
}

export interface EvolutionMonth {
  month: string;
  commits: number;
  milestones: Record<MilestoneKind, number>;
}

export interface EvolutionModule {
  id: string;
  label: string;
  /** Commits no período. */
  total: number;
  /** Um valor por mês do eixo, na mesma ordem. */
  months: readonly number[];
}

export interface Evolution {
  /** Os meses do eixo, contínuos, depois do período. */
  axis: readonly string[];
  rows: readonly EvolutionMonth[];
  modules: readonly EvolutionModule[];
  /** Módulos com commit no período que ficaram fora da lista dos mais ativos. */
  modulesBeyond: number;
  /** Os meses que a pessoa pode escolher como início ou fim: o eixo todo, antes do período. */
  span: readonly string[];
  /** Commits no período, e os do projeto inteiro na janela do índice. */
  commitsInPeriod: number;
  hasCommits: boolean;
  milestoneTotals: Record<MilestoneKind, number>;
  /** Marcos que cairiam fora de um eixo grande demais. */
  milestonesOutside: number;
}

const zeros = (): Record<MilestoneKind, number> => ({ knowledge: 0, decision: 0, shared: 0, harness: 0 });

export interface EvolutionInput {
  series: KnowledgeSeries | null;
  milestones: readonly Milestone[];
  period: Period;
  /** Só os módulos que o mapa mostra (pelos filtros) entram; nulo deixa todos. */
  moduleAllowed: ((id: string) => boolean) | null;
  /** Só os marcos de categorias que o filtro deixa passar; nulo deixa todos. */
  categoryAllowed: ((category: BrainCategory) => boolean) | null;
  labelOf: (moduleId: string) => string;
}

/**
 * Junta a série do índice e os marcos num só eixo de meses contínuos. Os marcos entram mesmo sem série (índice desligado): o eixo
 * então só tem os meses deles.
 */
export function buildEvolution({
  series,
  milestones,
  period,
  moduleAllowed,
  categoryAllowed,
  labelOf
}: EvolutionInput): Evolution {
  const usable = series !== null && series.state === 'read' ? series : null;
  const shownMilestones = milestones.filter(
    (milestone) => categoryAllowed === null || categoryAllowed(MILESTONE_CATEGORY[milestone.kind])
  );
  const ends = [
    ...(usable?.from ? [usable.from] : []),
    ...(usable?.to ? [usable.to] : []),
    ...shownMilestones.map((milestone) => milestone.month)
  ].filter((month) => MONTH.test(month));
  const first = ends.length > 0 ? ends.reduce((a, b) => (a < b ? a : b)) : null;
  const last = ends.length > 0 ? ends.reduce((a, b) => (a > b ? a : b)) : null;
  const wholeSpan = first !== null && last !== null ? monthsBetween(first, last) : [];
  const span = wholeSpan.slice(-MAX_AXIS_MONTHS);

  const from = period.from !== null && period.from > (span[0] ?? '') ? period.from : (span[0] ?? '');
  const to = period.to !== null && period.to < (span.at(-1) ?? '') ? period.to : (span.at(-1) ?? '');
  const axis = span.filter((month) => month >= from && month <= to);
  const position = new Map(axis.map((month, at) => [month, at]));

  const rows: EvolutionMonth[] = axis.map((month) => ({ month, commits: 0, milestones: zeros() }));
  let commitsInPeriod = 0;
  for (const item of usable?.project ?? []) {
    const at = position.get(item.month);
    if (at === undefined) continue;
    rows[at]!.commits += item.commits;
    commitsInPeriod += item.commits;
  }
  const milestoneTotals = zeros();
  let milestonesOutside = 0;
  for (const milestone of shownMilestones) {
    const at = position.get(milestone.month);
    if (at !== undefined) {
      rows[at]!.milestones[milestone.kind] += 1;
      milestoneTotals[milestone.kind] += 1;
    } else if (!span.includes(milestone.month) && milestone.month < (span[0] ?? '')) {
      milestonesOutside += 1;
    }
  }

  const ranked: EvolutionModule[] = [];
  for (const module of usable?.modules ?? []) {
    if (moduleAllowed !== null && !moduleAllowed(module.id)) continue;
    const months = axis.map(() => 0);
    let total = 0;
    for (const item of module.months) {
      const at = position.get(item.month);
      if (at === undefined) continue;
      months[at] = (months[at] ?? 0) + item.commits;
      total += item.commits;
    }
    if (total > 0) ranked.push({ id: module.id, label: labelOf(module.id), total, months });
  }
  // Empate desempata pelo nome: a ordem não pode depender de quem o motor listou primeiro.
  ranked.sort((a, b) => b.total - a.total || a.label.localeCompare(b.label, 'pt-BR', { numeric: true }));

  return {
    axis,
    rows,
    modules: ranked.slice(0, MAX_MODULES),
    modulesBeyond: Math.max(0, ranked.length - MAX_MODULES),
    span,
    commitsInPeriod,
    hasCommits: (usable?.commits ?? 0) > 0,
    milestoneTotals,
    milestonesOutside
  };
}

/** O que a série cobre, dito antes dos números: o intervalo do índice, o teto de 1.000 e o que ficou sem data. */
export function coverageNotes(series: KnowledgeSeries | null): string[] {
  if (series === null) return ['Não foi possível ler os commits do índice: só os marcos aparecem.'];
  if (series.state === 'unavailable') {
    return ['A inteligência local não está ligada, então os commits não foram lidos: só os marcos aparecem.'];
  }
  if (series.state === 'notIndexed') {
    return ['O projeto ainda não tem índice de commits: só os marcos aparecem.'];
  }
  if (series.commits === 0 || series.from === null || series.to === null) {
    return [
      series.undated > 0
        ? `O índice tem ${count(series.undated, 'commit', 'commits')} sem data: nenhum entra na série.`
        : 'O índice ainda não tem commits do histórico do git: só os marcos aparecem.'
    ];
  }
  const notes = [`A série vai de ${series.from} a ${series.to}.`];
  if (series.atCeiling) {
    notes.push('O índice guarda os 1.000 commits mais recentes; pode haver commits mais antigos que ele não tem.');
  }
  if (series.undated > 0) {
    notes.push(`${count(series.undated, 'commit sem data ficou', 'commits sem data ficaram')} fora da série.`);
  }
  if (series.modulesCut > 0) {
    notes.push(
      `${count(series.modulesCut, 'módulo com menos commits não está', 'módulos com menos commits não estão')} na lista.`
    );
  }
  return notes;
}

/** Os dois lados de um mês escolhido que não fazem sentido juntos (início depois do fim): o outro lado acompanha. */
export function withFrom(period: Period, from: string | null): Period {
  return { from, to: from !== null && period.to !== null && period.to < from ? from : period.to };
}

export function withTo(period: Period, to: string | null): Period {
  return { from: to !== null && period.from !== null && period.from > to ? to : period.from, to };
}

export const isWholePeriod = (period: Period) => period.from === null && period.to === null;

/** Mês como "dez/2026" nas escalas e na tabela. */
const MONTH_NAMES = ['jan', 'fev', 'mar', 'abr', 'mai', 'jun', 'jul', 'ago', 'set', 'out', 'nov', 'dez'];
export const monthLabel = (month: string) =>
  `${MONTH_NAMES[Number(month.slice(5, 7)) - 1] ?? month.slice(5, 7)}/${month.slice(0, 4)}`;
