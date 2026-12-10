import type { FindingDecision, GateResult, Review, ReviewFinding, ReviewSummary, ReviewView } from '@/shared/schema';

import { findingMode } from './finding-mode';

/**
 * Os números do painel da revisão. Tudo sai do que o motor já devolve: nenhum valor é estimado e nenhuma nota é inventada.
 * Uma verificação que não rodou nunca conta como aprovada.
 */

export type Severity = ReviewFinding['severity'];

export const SEVERITY_ORDER: readonly Severity[] = ['critical', 'high', 'medium', 'low', 'informational'];

export type CheckStatus = 'approved' | 'approved_with_warnings' | 'failed' | 'inconclusive' | 'not_run';

export interface ReviewCheck {
  id: string;
  label: string;
  source: 'judge' | 'gate';
  status: CheckStatus;
}

// O juiz da entrega só resume os demais: contá-lo junto repetiria o veredito.
const FINAL_JUDGE = 'final-delivery';
const EXECUTION_JUDGE = 'execution';

const JUDGE_STATUS: Record<Review['judges'][number]['verdict'], CheckStatus> = {
  approved: 'approved',
  approved_with_warnings: 'approved_with_warnings',
  rejected: 'failed',
  inconclusive: 'inconclusive',
  not_run: 'not_run'
};

// Bloqueada ou estourada não disse nada sobre o código; cancelada nem começou.
const GATE_STATUS: Record<GateResult['state'], CheckStatus> = {
  passed: 'approved',
  failed: 'failed',
  blocked: 'inconclusive',
  timed_out: 'inconclusive',
  not_run: 'not_run',
  cancelled: 'not_run'
};

/** As verificações da revisão: os juízes (menos o da entrega) e, quando a pessoa pediu, cada verificação do projeto. */
export function reviewChecks(review: Review): ReviewCheck[] {
  const judges = review.judges
    .filter((judge) => judge.id !== FINAL_JUDGE)
    .map((judge): ReviewCheck => ({
      id: judge.id,
      label: judge.name,
      source: 'judge',
      status: JUDGE_STATUS[judge.verdict]
    }));
  const gates = (review.gates ?? []).map((gate): ReviewCheck => ({
    id: gate.id,
    label: gate.command,
    source: 'gate',
    status: GATE_STATUS[gate.state]
  }));
  return [...judges, ...gates];
}

export interface CheckTotals {
  total: number;
  approved: number;
  approvedWithWarnings: number;
  failed: number;
  inconclusive: number;
  notRun: number;
  /** (aprovadas + aprovadas com ressalvas) ÷ total. Sem verificação nenhuma, não há taxa. */
  approvalRate: number | null;
  /** (aprovadas + com ressalvas + reprovadas) ÷ total: as que chegaram a um resultado. */
  completionRate: number | null;
}

export function checkTotals(checks: readonly ReviewCheck[]): CheckTotals {
  const count = (status: CheckStatus) => checks.filter((check) => check.status === status).length;
  const approved = count('approved');
  const approvedWithWarnings = count('approved_with_warnings');
  const failed = count('failed');
  const total = checks.length;
  const rate = (part: number) => (total === 0 ? null : part / total);
  return {
    total,
    approved,
    approvedWithWarnings,
    failed,
    inconclusive: count('inconclusive'),
    notRun: count('not_run'),
    approvalRate: rate(approved + approvedWithWarnings),
    completionRate: rate(approved + approvedWithWarnings + failed)
  };
}

export interface SeverityCount {
  severity: Severity;
  count: number;
}

/** Sempre as cinco gravidades, da maior para a menor, mesmo as zeradas: o gráfico não muda de forma entre revisões. */
export function severityCounts(findings: readonly ReviewFinding[]): SeverityCount[] {
  return SEVERITY_ORDER.map((severity) => ({
    severity,
    count: findings.filter((finding) => finding.severity === severity).length
  }));
}

const CATEGORY_LABEL: Record<string, string> = {
  bug: 'Defeito',
  security: 'Segurança',
  architecture: 'Arquitetura',
  reliability: 'Confiabilidade',
  performance: 'Desempenho',
  maintainability: 'Manutenibilidade',
  'requirement-compliance': 'Requisitos',
  compatibility: 'Compatibilidade'
};

export const categoryLabel = (category: string): string => CATEGORY_LABEL[category] ?? category;

export interface CategoryCount {
  category: string;
  label: string;
  count: number;
}

/** Só as categorias que têm achado, da mais cheia para a mais vazia; a ordem de empate é a do nome. */
export function categoryCounts(findings: readonly ReviewFinding[]): CategoryCount[] {
  const counts = new Map<string, number>();
  for (const finding of findings) counts.set(finding.category, (counts.get(finding.category) ?? 0) + 1);
  return [...counts]
    .map(([category, count]) => ({ category, label: categoryLabel(category), count }))
    .sort((a, b) => b.count - a.count || a.label.localeCompare(b.label, 'pt-BR'));
}

/** Descartar como falso positivo e aceitar o risco resolvem o achado; confirmar ou pedir correção não. */
export function isOpen(finding: ReviewFinding, decisions: readonly FindingDecision[]): boolean {
  const decision = decisions.find((item) => item.findingId === finding.id)?.decision;
  return decision !== 'dismissed_false_positive' && decision !== 'accepted_risk';
}

const SEVERITY_RANK = new Map(SEVERITY_ORDER.map((severity, index) => [severity, index]));
const MODE_RANK = { blocking: 0, warning: 1, informative: 2 } as const;

/** Do que pede ação primeiro: o que bloqueia, depois a gravidade. Só o que segue em aberto. */
export function priorityFindings(view: ReviewView, limit: number): ReviewFinding[] {
  return view.review.findings
    .filter((finding) => isOpen(finding, view.decisions))
    .sort(
      (a, b) =>
        MODE_RANK[findingMode(a)] - MODE_RANK[findingMode(b)] ||
        (SEVERITY_RANK.get(a.severity) ?? 0) - (SEVERITY_RANK.get(b.severity) ?? 0)
    )
    .slice(0, limit);
}

export interface Dimension {
  id: string;
  name: string;
  verdict: Review['judges'][number]['verdict'];
  /** Os critérios que o juiz aplicou, como o motor os escreveu. */
  criteria: readonly string[];
  /** Os achados que o juiz citou. */
  findingIds: readonly string[];
  summary: string;
  /** Só a dimensão das verificações do projeto tem: quantos comandos passaram, de quantos. */
  progress: { done: number; total: number } | null;
}

/** Uma entrada por juiz, sem nota própria: o veredito e os números são os dele. */
export function dimensions(review: Review): Dimension[] {
  const gates = review.gates ?? [];
  return review.judges
    .filter((judge) => judge.id !== FINAL_JUDGE)
    .map((judge) => ({
      id: judge.id,
      name: judge.name,
      verdict: judge.verdict,
      criteria: judge.criteria,
      findingIds: judge.findingIds,
      summary: judge.reason,
      progress:
        judge.id === EXECUTION_JUDGE && gates.length > 0
          ? { done: gates.filter((gate) => gate.state === 'passed').length, total: gates.length }
          : null
    }));
}

/** Da criação ao fim da revisão; nulo se as datas não fecham. */
export function reviewDurationMs(review: Pick<Review, 'createdAt' | 'finishedAt'>): number | null {
  const ms = Date.parse(review.finishedAt) - Date.parse(review.createdAt);
  return Number.isFinite(ms) && ms >= 0 ? ms : null;
}

export function formatReviewDuration(ms: number): string {
  if (ms < 1000) return 'menos de 1 s';
  const seconds = Math.round(ms / 1000);
  if (seconds < 60) return `${seconds} s`;
  return `${Math.floor(seconds / 60)} min ${String(seconds % 60).padStart(2, '0')} s`;
}

export const gatesDurationMs = (review: Review): number | null =>
  (review.gates ?? []).length === 0 ? null : (review.gates ?? []).reduce((sum, gate) => sum + gate.durationMs, 0);

/** Os problemas da revisão: o que o motor provou mais o que pede conferência. Recomendação não entra. */
export const problemCount = (counts: Pick<Review['counts'], 'confirmed' | 'needsCheck'>): number =>
  counts.confirmed + counts.needsCheck;

type Comparable = Pick<ReviewSummary, 'mode' | 'branch' | 'base' | 'head'>;

/** O histórico é recarregado depois da revisão: até lá a revisão aberta ainda não está nele, e entra daqui. */
export const historyWith = (history: readonly ReviewSummary[], review: ReviewSummary): ReviewSummary[] =>
  history.some((item) => item.id === review.id) ? [...history] : [...history, review];

/**
 * Duas revisões só se comparam quando olham para a mesma coisa: as alterações locais do projeto, ou a mesma branch contra a
 * mesma base. Um commit é um recorte único, e nada o compara com outro.
 */
function comparisonKey(item: Comparable): string | null {
  if (item.mode === 'working_tree') return 'working_tree';
  if (item.mode === 'branch') return `branch:${item.head ?? item.branch ?? ''}:${item.base ?? ''}`;
  return null;
}

/** A revisão comparável mais recente que veio antes desta. */
export function previousComparable(history: readonly ReviewSummary[], current: ReviewSummary): ReviewSummary | null {
  const key = comparisonKey(current);
  if (key === null) return null;
  const at = Date.parse(current.createdAt);
  return (
    history
      .filter((item) => item.id !== current.id && comparisonKey(item) === key && Date.parse(item.createdAt) < at)
      .sort((a, b) => Date.parse(b.createdAt) - Date.parse(a.createdAt))[0] ?? null
  );
}

export type Direction = 'up' | 'down' | 'same';

export interface Change {
  from: number;
  to: number;
  delta: number;
  direction: Direction;
}

export function change(from: number, to: number): Change {
  const delta = to - from;
  return { from, to, delta, direction: delta > 0 ? 'up' : delta < 0 ? 'down' : 'same' };
}

export interface EvolutionPoint {
  id: string;
  createdAt: string;
  verdict: ReviewSummary['verdict'];
  problems: number;
  confirmed: number;
  critical: number;
}

/** Das revisões comparáveis com a atual, da mais antiga para a mais nova. Com menos de duas não há evolução a mostrar. */
export function evolution(history: readonly ReviewSummary[], current: ReviewSummary): EvolutionPoint[] {
  const key = comparisonKey(current);
  if (key === null) return [];
  const points = history
    .filter((item) => comparisonKey(item) === key)
    .sort((a, b) => Date.parse(a.createdAt) - Date.parse(b.createdAt))
    .map((item) => ({
      id: item.id,
      createdAt: item.createdAt,
      verdict: item.verdict,
      problems: problemCount(item.counts),
      confirmed: item.counts.confirmed,
      critical: item.counts.bySeverity['critical'] ?? 0
    }));
  return points.length >= 2 ? points : [];
}

export type Trend = 'improving' | 'worsening' | 'stable';

/** Menos problemas que na revisão anterior comparável é melhora; mais é piora. Só compara dois pontos, sem projetar nada. */
export function trendOf(points: readonly EvolutionPoint[]): Trend | null {
  if (points.length < 2) return null;
  const last = points[points.length - 1]!;
  const before = points[points.length - 2]!;
  const { direction } = change(before.problems, last.problems);
  return direction === 'down' ? 'improving' : direction === 'up' ? 'worsening' : 'stable';
}
