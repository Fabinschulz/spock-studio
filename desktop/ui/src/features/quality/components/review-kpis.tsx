import { MetricGrid, MetricItem } from '@/shared/components';
import type { ReviewSummary, ReviewView } from '@/shared/schema';
import {
  AlertIcon,
  CheckCircleIcon,
  ComplianceIcon,
  DoneIcon,
  HourglassIcon,
  IdeaIcon,
  InfoIcon
} from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import type { FindingFilter } from '../domain/finding-filter';
import { findingMode } from '../domain/finding-mode';
import {
  change,
  checkTotals,
  isOpen,
  reviewChecks,
  severityCounts,
  type Change,
  type Severity
} from '../domain/review-metrics';

const percent = (rate: number | null) =>
  rate === null ? 'Indisponível' : rate.toLocaleString('pt-BR', { style: 'percent', maximumFractionDigits: 0 });

/** A tendência só aparece com uma revisão anterior comparável. Vai em texto e em seta: a cor não é o único sinal. */
function trend(delta: Change | null): string | undefined {
  if (delta === null) return undefined;
  if (delta.direction === 'same') return 'Igual à revisão anterior';
  return delta.direction === 'up'
    ? `▲ ${delta.delta} a mais que na anterior`
    : `▼ ${Math.abs(delta.delta)} a menos que na anterior`;
}

export interface KpiTargets {
  onShowFindings: (filter: Partial<FindingFilter>) => void;
  onShowRecommendations: () => void;
  onShowDimensions: () => void;
}

/**
 * Os indicadores do topo. Cada um conta o que o motor devolveu e leva ao detalhe que o explica. Sem nota de qualidade: o
 * motor não tem metodologia de nota, e uma conta inventada aqui pareceria aprovação.
 */
export function ReviewKpis({
  view,
  previous,
  targets
}: {
  view: ReviewView;
  previous: ReviewSummary | null;
  targets: KpiTargets;
}) {
  const { review, decisions } = view;
  const totals = checkTotals(reviewChecks(review));
  const bySeverity = new Map(severityCounts(review.findings).map((item) => [item.severity, item.count]));
  const withoutResult = totals.inconclusive + totals.notRun;
  const concluded = totals.approved + totals.approvedWithWarnings + totals.failed;
  const recommendations = review.findings.filter((finding) => findingMode(finding) === 'informative');
  const pending = recommendations.filter((finding) => isOpen(finding, decisions)).length;
  const approvedTotal = totals.approved + totals.approvedWithWarnings;

  const severity = (level: Severity, label: string, tone: 'danger' | 'warning' | 'info', icon: ReactNode) => {
    const count = bySeverity.get(level) ?? 0;
    const delta = previous ? change(previous.counts.bySeverity[level] ?? 0, count) : null;
    return (
      <MetricItem
        label={label}
        value={count}
        hint={trend(delta)}
        tone={count > 0 ? tone : 'neutral'}
        iconTone={tone}
        icon={icon}
        help={`Achados de gravidade ${label.toLowerCase()} nesta revisão, confirmados ou a conferir.`}
        actionLabel={`${label}: ${count}. Ver na lista`}
        onSelect={() => targets.onShowFindings({ severity: level })}
      />
    );
  };

  return (
    <MetricGrid aria-label="Indicadores da revisão" density="compact">
      <MetricItem
        label="Verificações"
        value={totals.total}
        hint="juízes e verificações do projeto"
        icon={<ComplianceIcon fontSize="inherit" />}
        help="Os juízes que avaliam a alteração mais as verificações do projeto que você pediu. O juiz da entrega não entra: ele só resume os outros."
        actionLabel={`Verificações: ${totals.total}. Ver por dimensão`}
        onSelect={targets.onShowDimensions}
      />
      <MetricItem
        label="Concluídas"
        value={percent(totals.completionRate)}
        hint={`${concluded} de ${totals.total} com resultado`}
        icon={<DoneIcon fontSize="inherit" />}
        help="Verificações que chegaram a um resultado (aprovada, com ressalvas ou reprovada) dividido pelo total. Não executada e inconclusiva não contam."
        actionLabel={`Concluídas: ${percent(totals.completionRate)}. Ver por dimensão`}
        onSelect={targets.onShowDimensions}
      />
      <MetricItem
        label="Aprovadas"
        value={approvedTotal}
        hint={`${percent(totals.approvalRate)} do total`}
        icon={<CheckCircleIcon fontSize="inherit" />}
        iconTone="success"
        help="Verificações aprovadas, com ou sem ressalvas, dividido pelo total. O que não rodou fica no total e nunca conta como aprovado."
        actionLabel={`Aprovadas: ${approvedTotal}. Ver por dimensão`}
        onSelect={targets.onShowDimensions}
      />
      <MetricItem
        label="Sem resultado"
        value={withoutResult}
        hint="não rodaram ou ficaram inconclusivas"
        tone={withoutResult > 0 ? 'warning' : 'neutral'}
        iconTone="warning"
        icon={<HourglassIcon fontSize="inherit" />}
        help="Verificações que não rodaram, ou que rodaram e não chegaram a uma conclusão. Nenhuma conta como aprovada."
        actionLabel={`Sem resultado: ${withoutResult}. Ver por dimensão`}
        onSelect={targets.onShowDimensions}
      />
      {severity('critical', 'Críticos', 'danger', <AlertIcon fontSize="inherit" />)}
      {severity('high', 'Graves', 'danger', <AlertIcon fontSize="inherit" />)}
      {severity('medium', 'Médios', 'warning', <AlertIcon fontSize="inherit" />)}
      {severity('low', 'Baixos', 'info', <InfoIcon fontSize="inherit" />)}
      <MetricItem
        label="Recomendações"
        value={pending}
        hint={`de ${recommendations.length}, ainda em aberto`}
        icon={<IdeaIcon fontSize="inherit" />}
        help="Achados só informativos, que não bloqueiam a entrega. Descartar ou aceitar o risco tira da conta."
        actionLabel={`Recomendações em aberto: ${pending}. Ver na lista`}
        onSelect={targets.onShowRecommendations}
      />
    </MetricGrid>
  );
}
