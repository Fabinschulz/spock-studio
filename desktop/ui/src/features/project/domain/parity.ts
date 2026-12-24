import type {
  ModernizationPair,
  ParityCapability,
  ParityCounterpart,
  ParityDeclaration,
  ParityEvidence,
  ParityReport,
  ParityState,
  ParityStateItem,
  ParitySustainedBy,
  ParityValidation,
  ParityVerdict
} from '@/shared/schema';
import { plural } from '@/shared/utils';
import type { Tone } from '@mariliz/ui-kit';

import type { ParityDeclarationRequest } from '../service/project-api';

export const NO_DATA = 'Sem dado';

/** O teto do motivo de uma declaração no motor. */
export const PARITY_REASON_MAX = 2000;

/**
 * "Não implementado" recebe o tom neutro de propósito: aqui ele quer dizer que o casamento não achou correspondente, e
 * pintá-lo de erro afirmaria mais do que a evidência afirma.
 */
export const PARITY_STATE: Record<ParityState, { label: string; tone: Tone; hint: string }> = {
  implemented: {
    label: 'Implementado',
    tone: 'success',
    hint: 'Há correspondente no moderno que sustenta a funcionalidade.'
  },
  partial: {
    label: 'Parcialmente implementado',
    tone: 'warning',
    hint: 'Há correspondente, mas chamadas externas do legado ficaram sem cobertura.'
  },
  not_implemented: {
    label: 'Não implementado',
    tone: 'neutral',
    hint: 'O casamento não achou correspondente no moderno. Não prova que a funcionalidade não existe lá.'
  },
  different_behavior: {
    label: 'Comportamento diferente',
    tone: 'danger',
    hint: 'Um cenário observado no legado falhou no moderno.'
  },
  replaced: {
    label: 'Substituído por outra solução',
    tone: 'info',
    hint: 'Você declarou que outra solução substitui a funcionalidade.'
  },
  dependency_not_migrated: {
    label: 'Dependência não migrada',
    tone: 'warning',
    hint: 'Depende de algo do legado que não está no destino.'
  },
  rule_not_identified: {
    label: 'Regra não identificada',
    tone: 'warning',
    hint: 'Uma regra de negócio aprovada não tem correspondente no destino.'
  },
  needs_human_validation: {
    label: 'Necessita validação humana',
    tone: 'warning',
    hint: 'A evidência não decide: só há candidatos, ou a evidência se contradiz.'
  },
  not_applicable: {
    label: 'Não aplicável ao destino',
    tone: 'neutral',
    hint: 'Você declarou que a funcionalidade não se aplica ao destino.'
  }
};

/** Só os estados que afirmam presença no destino levam o qualificador de validação. */
export const STATES_WITH_VALIDATION: readonly ParityState[] = ['implemented', 'partial', 'replaced'];

const VALIDATION_LABEL: Record<ParityValidation, string> = { validated: 'validado', not_validated: 'não validado' };

/** O qualificador ao lado do estado; nulo nos estados que não afirmam presença no destino. */
export const validationLabel = (validation: ParityValidation | null) =>
  validation ? VALIDATION_LABEL[validation] : null;

const REASON_TEXT: Record<string, string> = {
  declared_not_applicable: 'Você declarou que não se aplica ao destino.',
  declared_replaced: 'Você declarou que outra solução a substitui.',
  evidence_conflict: 'A evidência se contradiz: parte aponta o par e parte o nega.',
  scenario_failed: 'Um cenário observado no legado falhou no moderno.',
  rule_unmatched: 'Uma regra aprovada do legado não tem correspondente no destino.',
  calls_uncovered: 'Há chamadas externas do legado que nenhum par que sustenta cobre.',
  sustained: 'Um par no moderno sustenta a funcionalidade.',
  dependency_absent: 'Uma dependência do legado não está no destino.',
  only_ambiguous: 'Só há candidatos: nenhum par foi casado pelo contrato.',
  all_refused: 'Você recusou todos os pares propostos.',
  no_counterpart: 'O casamento não achou correspondente no moderno.'
};

/** A linha da tabela de decisão que decidiu o estado, em palavras; uma linha que a tela ainda não conhece sai como veio. */
export const reasonText = (reason: string) => REASON_TEXT[reason] ?? reason;

const SUSTAINED_BY_LABEL: Record<ParitySustainedBy, string> = {
  behavior: 'Comportamento observado',
  contract: 'Contrato (rota e chamadas externas)',
  data: 'Dados',
  structure: 'Estrutura',
  text: 'Texto (nome parecido)',
  declaration: 'Declaração da pessoa',
  rule: 'Regra',
  none: 'Nenhuma (sem correspondente)'
};

/** A classe de evidência que sustenta o estado; no resumo ela vem como texto, e uma classe nova sai como veio. */
export const sustainedByLabel = (name: string) => (SUSTAINED_BY_LABEL as Record<string, string>)[name] ?? name;

const CONFIDENCE_LABEL: Record<string, string> = {
  resolved: 'Resolvida',
  approved: 'Aprovada pela pessoa',
  extracted: 'Extraída do código',
  declared: 'Declarada',
  inferred: 'Inferida',
  ambiguous: 'Ambígua',
  broken: 'Quebrada',
  none: 'Nenhuma'
};

/** A menor classe de confiança entre as evidências; nula quando a funcionalidade não tem correspondência nenhuma. */
export const confidenceLabel = (confidence: string | null) =>
  confidence === null ? CONFIDENCE_LABEL.none! : (CONFIDENCE_LABEL[confidence] ?? confidence);

const COUNTERPART_KIND: Record<string, string> = {
  matched: 'Casada pelo contrato',
  conflicting: 'Evidência em conflito',
  grouped: 'Grupo: o contrato não escolhe o par',
  candidate: 'Candidata',
  declared: 'Apontada por você'
};

export const counterpartKindLabel = (kind: string) => COUNTERPART_KIND[kind] ?? kind;

export const COUNTERPART_ROLE: Record<ParityCounterpart['role'], { label: string; tone: Tone }> = {
  sustains: { label: 'Sustenta', tone: 'success' },
  open: { label: 'Em aberto', tone: 'warning' },
  refused: { label: 'Recusada', tone: 'neutral' }
};

export const VERDICT: Record<ParityVerdict, { action: string; done: string; aboutPair: boolean }> = {
  confirm: { action: 'Confirmar o par', done: 'Par confirmado', aboutPair: true },
  refuse: { action: 'Recusar o par', done: 'Par recusado', aboutPair: true },
  replaced: { action: 'Substituído por outra solução', done: 'Substituído por outra solução', aboutPair: false },
  not_applicable: { action: 'Não aplicável ao destino', done: 'Não aplicável ao destino', aboutPair: false }
};

const KIND_LABEL: Record<string, string> = {
  page: 'Tela',
  layout: 'Layout',
  endpoint: 'Endpoint',
  redirect: 'Redirecionamento'
};

export const capabilityKindLabel = (kind: string) => KIND_LABEL[kind] ?? kind;

/** Como a funcionalidade é escrita na tela: o verbo e a rota; sem rota resolvida, o caminho; sem os dois, o id do índice. */
export function capabilityName(capability: ParityCapability): string {
  const where = capability.route ?? capability.path;
  if (!where) return capability.id;
  return capability.method ? `${capability.method.toUpperCase()} ${where}` : where;
}

const callText = (call: ParityEvidence['calls'][number]) => `${call.method || 'verbo não escrito'} ${call.path}`;

const calls = (count: number) => plural(count, 'chamada externa', 'chamadas externas');

const FINDING_TEXT: Record<string, (item: ParityEvidence) => string> = {
  route_equal: (item) => `Mesma rota: ${item.legacy ?? NO_DATA}`,
  route_differs: (item) => `Rota diferente: ${item.legacy ?? NO_DATA} no legado e ${item.modern ?? NO_DATA} no moderno`,
  calls_same: (item) => `O mesmo conjunto de chamadas externas (${item.count})`,
  calls_contained: (item) => `${calls(item.count)} em comum: o conjunto de um lado contém o do outro`,
  calls_overlap: (item) => `${calls(item.count)} em comum, a maior parte do conjunto`,
  calls_partial: (item) => `${calls(item.count)} em comum, a menor parte do conjunto`,
  calls_disjoint: () => 'Nenhuma chamada externa em comum',
  calls_only_legacy: (item) => `${calls(item.count)} só no legado`,
  calls_only_modern: (item) => `${calls(item.count)} só no moderno`,
  shape_equal: () => 'O conjunto de chamadas tem a mesma forma (verbos, segmentos e parâmetros)',
  name_similar: (item) => `Nome parecido: ${item.tokens.join(', ')}`
};

export interface EvidenceLine {
  text: string;
  confidence: string;
  calls: string[];
  notes: string[];
}

/** Uma evidência em palavras, com a classe dela, as chamadas que a sustentam e o que ficou sem conferir. */
export function evidenceLine(item: ParityEvidence): EvidenceLine {
  const notes: string[] = [];
  if (item.verbUnknown > 0) notes.push(`${item.verbUnknown} comparada(s) só pelo caminho: o verbo não foi conferido.`);
  if (item.omitted > 0) notes.push(`Mais ${item.omitted} não listada(s).`);
  return {
    text: FINDING_TEXT[item.finding]?.(item) ?? `${item.kind}: ${item.finding}`,
    confidence: confidenceLabel(item.confidence),
    calls: item.calls.map(callText),
    notes
  };
}

const NOT_COMPARED: Record<string, string> = {
  route_layout: 'Rota não comparada: um layout não tem rota própria.',
  route_unresolved: 'Rota não comparada: um dos lados não tem rota resolvida.',
  calls_legacy_side: 'Chamadas não comparadas: no legado nenhuma chamada externa distingue uma tela da outra.',
  calls_modern_side: 'Chamadas não comparadas: no moderno nenhuma chamada externa distingue uma tela da outra.',
  calls_legacy_empty: 'Chamadas não comparadas: a funcionalidade do legado não tem chamada externa própria.',
  calls_modern_empty: 'Chamadas não comparadas: a funcionalidade do moderno não tem chamada externa própria.'
};

export const notComparedText = (code: string) => NOT_COMPARED[code] ?? code;

export const missingCallText = callText;

/**
 * O motor escreve "capacidade" nos pontos cegos e nas limitações, que também vão para os agentes. Na tela esse nome já é
 * do inventário de assistentes de IA, então a frase do motor é mostrada com "funcionalidade" (DD-PBI-17).
 */
export const screenWording = (text: string) =>
  text.replace(/capacidade(s?)/g, 'funcionalidade$1').replace(/Capacidade(s?)/g, 'Funcionalidade$1');

const SIDE_LABEL: Record<string, string> = { legacy: 'legado', modern: 'moderno' };

export const sideLabel = (side: string) => SIDE_LABEL[side] ?? side;

export type ParityStanding = 'unanswered' | 'not_computed' | 'stale' | 'unverified' | 'ready';

/** Em que pé está o resultado do par: só `ready` tem estados para mostrar. */
export function parityStanding(report: ParityReport): ParityStanding {
  if (!report.answered) return 'unanswered';
  if (report.matching.valid && report.summary) return 'ready';
  if (report.matching.state === 'stale' || report.space.state === 'stale') return 'stale';
  if (report.matching.state === 'absent') return 'not_computed';
  return 'unverified';
}

export const STANDING: Record<ParityStanding, { label: string; tone: Tone; hint: string }> = {
  unanswered: {
    label: 'Sem resposta',
    tone: 'danger',
    hint: 'O runtime de IA não respondeu: os estados não foram lidos. Isso não diz nada sobre a migração.'
  },
  not_computed: {
    label: 'Ainda não calculada',
    tone: 'neutral',
    hint: 'O casamento deste par ainda não foi calculado. Nada foi comparado, e isso não quer dizer que nada foi migrado.'
  },
  stale: {
    label: 'Resultado desatualizado',
    tone: 'warning',
    hint: 'O índice de um dos projetos mudou depois do cálculo: o resultado guardado não vale mais e não é mostrado.'
  },
  unverified: {
    label: 'Não conferida',
    tone: 'warning',
    hint: 'Não foi possível conferir se o resultado guardado ainda vale: ele não é mostrado.'
  },
  ready: {
    label: 'Calculada',
    tone: 'success',
    hint: 'Os estados são recalculados a cada leitura, a partir do casamento guardado e das suas declarações.'
  }
};

/** De que lado o índice mudou depois do cálculo; nulo quando o motor não disse qual. */
export function staleSidesText(report: ParityReport): string | null {
  const sides = report.space.staleSides.map(sideLabel);
  if (sides.length === 0) return null;
  return sides.length === 1
    ? `Mudou o índice do projeto ${sides[0]}.`
    : `Mudaram os índices dos projetos ${sides.join(' e ')}.`;
}

interface Unreadable {
  spot: string;
  states: ParityState[];
  validated: boolean;
}

// Cada leitura que falta ao motor tira do alcance os estados que só saem dela; o motor diz qual falta nos pontos cegos.
const UNREADABLE: Unreadable[] = [
  { spot: 'behavior_not_observed', states: ['different_behavior'], validated: true },
  { spot: 'dependencies_not_read', states: ['dependency_not_migrated'], validated: false },
  { spot: 'rules_not_read', states: ['rule_not_identified'], validated: false }
];

export interface ParityReach {
  /** Os estados que esta leitura não tem como dar, porque o fato de que dependem não foi lido. */
  states: ParityState[];
  /** Falso quando nenhum comportamento foi observado: nada sai como validado. */
  validated: boolean;
}

/** O que esta leitura não consegue afirmar. Sai dos pontos cegos do motor, não de uma lista fixa da tela. */
export function parityReach(report: ParityReport): ParityReach {
  const missing = UNREADABLE.filter((item) => report.blindSpots.some((spot) => spot.kind === item.spot));
  return {
    states: missing.flatMap((item) => item.states),
    validated: !missing.some((item) => item.validated)
  };
}

export interface StateGroup {
  state: ParityState;
  items: ParityStateItem[];
}

/** As funcionalidades do legado por estado, na ordem do relatório; estado sem item não vira grupo. */
export function groupByState(items: ParityStateItem[], order: readonly ParityState[]): StateGroup[] {
  return order
    .map((state) => ({ state, items: items.filter((item) => item.state === state) }))
    .filter((group) => group.items.length > 0);
}

const EFFECT_LABEL: Record<string, string> = {
  applied: 'Aplicada',
  idle: 'Sem efeito nesta leitura',
  overridden: 'Vencida por outra mais nova',
  orphaned: 'Órfã'
};

export interface DeclarationRow {
  declaration: ParityDeclaration;
  legacy: string;
  modern: string | null;
  /** O que a declaração fez nesta leitura, ou quem a substituiu. */
  standing: string;
  orphaned: boolean;
}

/**
 * As declarações guardadas com o que cada uma fez nesta leitura. O nome da funcionalidade sai do relatório quando ela ainda
 * existe; na órfã sobra só o id com que foi declarada.
 */
export function declarationRows(declarations: ParityDeclaration[], report: ParityReport): DeclarationRow[] {
  const names = new Map<string, string>();
  for (const item of report.items) {
    names.set(item.capability.id, capabilityName(item.capability));
    for (const counterpart of item.counterparts) names.set(counterpart.modern.id, capabilityName(counterpart.modern));
  }
  for (const capability of report.modernOnly) names.set(capability.id, capabilityName(capability));
  const effects = new Map(report.declarations.map((effect) => [effect.id, effect]));

  return declarations.map((declaration) => {
    const effect = effects.get(declaration.id);
    const orphaned = effect?.effect === 'orphaned';
    return {
      declaration,
      legacy: names.get(declaration.legacyCapabilityId) ?? declaration.legacyCapabilityId,
      modern: declaration.modernCapabilityId
        ? (names.get(declaration.modernCapabilityId) ?? declaration.modernCapabilityId)
        : null,
      standing: declarationStanding(declaration, effect),
      orphaned
    };
  });
}

function declarationStanding(
  declaration: ParityDeclaration,
  effect: ParityReport['declarations'][number] | undefined
): string {
  if (!declaration.inForce) return `Substituída por ${declaration.supersededBy ?? NO_DATA}`;
  if (!effect) return 'Em vigor (efeito não lido)';
  if (effect.effect !== 'orphaned') return EFFECT_LABEL[effect.effect] ?? effect.effect;
  const gone = effect.missing.map(sideLabel).join(' e ');
  return gone ? `Órfã: a funcionalidade do ${gone} não existe mais no índice` : 'Órfã';
}

/** O autor é o papel de quem gravou: o produto não tem usuário nomeado. */
export const authorLabel = (author: string) => (author === 'person' ? 'Você' : author);

export interface DeclarationSubject {
  verdict: ParityVerdict;
  legacy: ParityCapability;
  modern: ParityCapability | null;
}

/** O que a pessoa está prestes a gravar, em uma frase, para a confirmação. */
export function declarationSentence({ verdict, legacy, modern }: DeclarationSubject): string {
  const from = `${capabilityName(legacy)} (legado)`;
  const to = modern ? `${capabilityName(modern)} (moderno)` : NO_DATA;
  switch (verdict) {
    case 'confirm':
      return `${from} corresponde a ${to}.`;
    case 'refuse':
      return `${from} não corresponde a ${to}.`;
    case 'replaced':
      return `${from} foi substituída por outra solução no destino.`;
    case 'not_applicable':
      return `${from} não se aplica ao destino.`;
  }
}

/** O motivo é obrigatório nas declarações sobre a funcionalidade do legado; nas de par ele é opcional. */
export const reasonRequired = (verdict: ParityVerdict) => !VERDICT[verdict].aboutPair;

export function declarationRequest(subject: DeclarationSubject, reason: string): ParityDeclarationRequest {
  const text = reason.trim();
  return {
    verdict: subject.verdict,
    legacyCapabilityId: subject.legacy.id,
    modernCapabilityId: VERDICT[subject.verdict].aboutPair ? (subject.modern?.id ?? null) : null,
    reason: text === '' ? null : text
  };
}

/** Os pares em que o projeto aberto é um dos lados. */
export const pairsOf = (pairs: ModernizationPair[], projectId: string) =>
  pairs.filter((pair) => pair.legacy.projectId === projectId || pair.modern.projectId === projectId);

export const pairLabel = (pair: ModernizationPair) =>
  `${pair.legacy.displayName} (legado) e ${pair.modern.displayName} (moderno)`;

/** O lado do par que saiu das pastas autorizadas; nulo quando os dois podem ser lidos. */
export function unauthorizedSide(pair: ModernizationPair): string | null {
  const gone = [
    pair.legacy.authorized ? null : `${pair.legacy.displayName} (legado)`,
    pair.modern.authorized ? null : `${pair.modern.displayName} (moderno)`
  ].filter((name) => name !== null);
  return gone.length > 0 ? gone.join(' e ') : null;
}

export type PairRole = 'legacy' | 'modern';

/** Os dois lados do par novo, a partir do papel que a pessoa deu ao projeto aberto. */
export function pairRequest(projectId: string, role: PairRole, otherProjectId: string) {
  return role === 'legacy'
    ? { legacyProjectId: projectId, modernProjectId: otherProjectId }
    : { legacyProjectId: otherProjectId, modernProjectId: projectId };
}
