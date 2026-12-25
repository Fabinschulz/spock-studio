import {
  NO_DATA_APPROVAL,
  dataReady,
  dataRunApproval,
  kindLabel,
  scenarioStateLabel,
  scenarioTone,
  type DataApprovalState
} from '@/features/quality-assessment';
import type {
  AssessmentSummary,
  ParityCapability,
  ParityObservation,
  ParityReviewedScenario,
  ParityScenarioReview,
  PlanStep,
  TestDataView
} from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';
import type { Tone } from '@mariliz/ui-kit';

import type { ParityObserveRequest } from '../service/project-api';
import { NO_DATA, capabilityName, sideLabel } from './parity';

export type ObservedSide = 'legacy' | 'modern';

export const OBSERVED_SIDES: readonly ObservedSide[] = ['legacy', 'modern'];

type Outcome = ParityObservation['scenarios'][number]['outcome'];
type SideResult = ParityObservation['scenarios'][number]['legacy'];

/**
 * O desfecho de um cenário compara um lado com o outro. "Sem dado" recebe o tom neutro de propósito: não conta a favor
 * nem contra, e pintá-lo de erro afirmaria uma reprovação que a execução não deu.
 */
export const OUTCOME: Record<Outcome, { label: string; tone: Tone; hint: string }> = {
  agree: { label: 'Concorda', tone: 'success', hint: 'Passou no legado e no moderno' },
  diverge: { label: 'Diverge', tone: 'danger', hint: 'Passou num lado e falhou no outro' },
  no_data: { label: NO_DATA, tone: 'neutral', hint: 'Não conta a favor nem contra' }
};

const NO_DATA_REASON: Record<string, string> = {
  both_failed: 'Falhou nos dois lados: o cenário não descreve o legado. Corrija o cenário.',
  legacy_not_observed: 'Não rodou até o fim no legado.',
  modern_not_observed: 'Não rodou até o fim no moderno.',
  neither_observed: 'Não rodou até o fim em nenhum dos dois lados.'
};

/** Por que um cenário ficou sem dado; vazio nos outros desfechos. */
export const noDataReason = (reason: string | null) => (reason ? (NO_DATA_REASON[reason] ?? reason) : '');

const MISSING: Record<string, string> = {
  execution_missing: 'Sem execução',
  other_execution: 'Resultado de outra execução',
  scenario_missing: 'Fora do resultado'
};

/** O que a execução do cenário deu num lado, com as mesmas palavras da avaliação do sistema. */
export function sideResult(side: SideResult): { label: string; tone: Tone } {
  if (side.state === 'running') return { label: 'Executando', tone: 'info' };
  if (side.state === 'missing') return { label: MISSING[side.code ?? ''] ?? NO_DATA, tone: 'neutral' };
  return { label: scenarioStateLabel(side.state), tone: scenarioTone(side.state) };
}

/** A funcionalidade pelo nome que a paridade usa; a que a leitura não conhece aparece pelo id que o cenário cita. */
export const citedCapability = (capability: ParityCapability | null, id: string) =>
  capability ? capabilityName(capability) : id;

export interface ScenarioPath {
  /** O caminho só deste lado, antes dos passos comuns. */
  own: PlanStep[];
  /** O que os dois lados rodam igual: todas as expectativas ficam aqui. */
  common: PlanStep[];
}

export function scenarioPath(scenario: ParityReviewedScenario, side: ObservedSide): ScenarioPath {
  const { ownSteps, steps } = scenario[side];
  return { own: steps.slice(0, ownSteps), common: steps.slice(ownSteps) };
}

/**
 * Os passos comuns são os mesmos nos dois lados, a menos do endereço de entrada. Quando o endereço muda, a tela mostra os
 * dois; quando não, mostra a lista uma vez.
 */
export function sameCommonSteps(scenario: ParityReviewedScenario): boolean {
  return (
    JSON.stringify(scenarioPath(scenario, 'legacy').common) === JSON.stringify(scenarioPath(scenario, 'modern').common)
  );
}

export const hasOwnPath = (scenario: ParityReviewedScenario) => scenario.legacy.ownSteps + scenario.modern.ownSteps > 0;

/** O que a conferência dos pares de funcionalidades conseguiu dizer; nulo quando conferiu tudo. */
export function capabilityCheckText(review: ParityScenarioReview): string | null {
  if (!review.valid || review.capabilities === 'checked') return null;
  return review.capabilities === 'partial'
    ? 'A leitura da paridade veio cortada: um par que não aparece nela não pôde ser conferido.'
    : 'Os pares de funcionalidades não foram conferidos: a paridade deste par não está calculada para a revisão atual dos dois índices. Calcule a paridade acima para saber se o resultado destes cenários vai contar.';
}

/** As avaliações que podem executar: abertas e com o ambiente conferido. As outras o motor recusaria. */
export const runnableAssessments = (assessments: AssessmentSummary[]) =>
  assessments.filter((assessment) => assessment.state === 'open' && assessment.environment === 'done');

export const assessmentLabel = (assessment: AssessmentSummary) =>
  `${assessment.baseUrl} · ${kindLabel(assessment.kind)} · ${formatEngineDate(assessment.createdAt)}`;

/** O que a pessoa decidiu nesta tela antes de mandar executar. Nada daqui vai para o disco. */
export interface ObserveDraft {
  assessments: Record<ObservedSide, string | null>;
  /** A impressão dos cenários que ela leu e aprovou. Mudar o arquivo troca a impressão e a aprovação deixa de valer. */
  approvedHash: string | null;
  /** Os cenários com escrita declarada que ela confirmou. */
  confirmed: string[];
  data: Record<ObservedSide, DataApprovalState>;
}

export const EMPTY_DRAFT: ObserveDraft = {
  assessments: { legacy: null, modern: null },
  approvedHash: null,
  confirmed: [],
  data: { legacy: NO_DATA_APPROVAL, modern: NO_DATA_APPROVAL }
};

export const scenariosWithWrites = (review: ParityScenarioReview) =>
  review.scenarios.filter((scenario) => scenario.writes.length > 0);

/** Os dados de teste da avaliação escolhida num lado, como a tela os tem agora. */
export interface SideData {
  /** Nulo enquanto não chegou, quando falhou e quando não há avaliação escolhida. */
  view: TestDataView | null;
  state: 'idle' | 'loading' | 'failed' | 'ready';
}

/** O que ainda falta para mandar executar, em frases; vazio quando o pedido já pode sair. Quem recusa de verdade é o motor. */
export function observeBlockers(
  review: ParityScenarioReview,
  draft: ObserveDraft,
  data: Record<ObservedSide, SideData>,
  running: boolean
): string[] {
  if (!review.valid || !review.hash) return ['Os cenários gravados não passam na conferência.'];
  const blockers: string[] = [];
  if (running) blockers.push('Há uma observação em andamento: espere as duas execuções terminarem.');
  for (const side of OBSERVED_SIDES) {
    if (!draft.assessments[side]) blockers.push(`Escolha a avaliação do sistema do ${sideLabel(side)}.`);
    else if (data[side].state === 'loading') blockers.push(`Lendo os dados de teste do ${sideLabel(side)}.`);
    else if (data[side].state === 'failed')
      blockers.push(`Não foi possível ler os dados de teste do ${sideLabel(side)}. Escolha a avaliação de novo.`);
    else if (!dataReady(data[side].view, draft.data[side]))
      blockers.push(`Aprove o plano de dados de teste do ${sideLabel(side)}.`);
  }
  if (draft.approvedHash !== review.hash) blockers.push('Marque que leu e aprova os cenários.');
  return blockers;
}

/** O pedido que vai ao motor; nulo enquanto falta escolher uma das avaliações. */
export function observeRequest(
  review: ParityScenarioReview,
  draft: ObserveDraft,
  data: Record<ObservedSide, SideData>
): ParityObserveRequest | null {
  const { legacy, modern } = draft.assessments;
  if (!review.hash || !legacy || !modern) return null;
  const written = new Set(scenariosWithWrites(review).map((scenario) => scenario.id));
  return {
    scenariosHash: review.hash,
    legacyAssessmentId: legacy,
    modernAssessmentId: modern,
    confirmedScenarios: draft.confirmed.filter((id) => written.has(id)),
    legacyData: dataRunApproval(data.legacy.view, draft.data.legacy),
    modernData: dataRunApproval(data.modern.view, draft.data.modern)
  };
}

/** Os cenários com escrita que a pessoa não confirmou ficam sem executar: a tela diz quantos antes do pedido. */
export function unconfirmedWrites(review: ParityScenarioReview, confirmed: string[]): number {
  return scenariosWithWrites(review).filter((scenario) => !confirmed.includes(scenario.id)).length;
}

/** A frase do total: contagens, nunca proporção. */
export function totalsText({ agree, diverge, noData }: ParityObservation['totals']): string {
  return [
    plural(agree, 'cenário concorda', 'cenários concordam'),
    plural(diverge, 'diverge', 'divergem'),
    `${noData} sem dado`
  ].join(', ');
}
