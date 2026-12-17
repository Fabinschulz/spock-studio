import {
  isSucceededRun,
  isTerminalState,
  type ProjectTaskDelivery,
  type TaskPullRequest,
  type TimelineEvent,
  type WorkflowSnapshot
} from '@/shared/schema';
import { plural, type RememberedRequest } from '@/shared/utils';

/**
 * A orientação da tela de Execução: em que ponto o pedido está, o que isso quer dizer e o que a pessoa faz agora. Tudo sai
 * dos eventos e do resultado que o motor publicou, mais o pedido que a pessoa fez neste computador (quando ainda se
 * lembra dele). Nada aqui supõe uma etapa que não tenha acontecido.
 */

type Result = WorkflowSnapshot['result'];

export type StepId = 'request' | 'context' | 'plan' | 'impact' | 'approval' | 'result' | 'implement' | 'deliver';
export type JourneyState = 'done' | 'current' | 'upcoming' | 'attention' | 'failed' | 'skipped';
export type JourneyStep = { id: StepId; label: string; state: JourneyState };
export type GuideTone = 'info' | 'success' | 'warning' | 'danger';
export type CheckState = 'ok' | 'info' | 'warning';
export type RequestCheck = { id: string; state: CheckState; text: string };

/** O que a pessoa pode fazer a seguir; a tela liga cada um ao gesto certo. A primeira é a principal. */
export type GuideActionId =
  | 'jump-approval'
  | 'see-result'
  | 'implement'
  | 'show-handoff'
  | 'check-delivery'
  | 'find-pr'
  | 'open-pr'
  | 'see-pr'
  | 'configure-model'
  | 'retry-with-model'
  | 'retry'
  | 'new-request';

export type GuideChip = { id: string; label: string; tone: 'neutral' | 'success' | 'warning' };

export type RunGuide = {
  tone: GuideTone;
  /** O que o Spock está fazendo, ou o que aconteceu, numa frase curta. */
  headline: string;
  /** O resto do texto fica no painel de detalhes, não na tela. */
  detail: string;
  actions: GuideActionId[];
  /** O resultado de relance, quando a execução terminou. */
  chips: GuideChip[];
  /** Verdadeiro enquanto o motor trabalha ou espera a pessoa: a tela mostra o indicador de atividade. */
  live: 'working' | 'waiting' | null;
  /** O que este tipo de execução é, e o que ele não faz. */
  nature: string;
  next: string;
  changes: string;
  journey: JourneyStep[];
  checks: RequestCheck[];
};

const ORDER: readonly StepId[] = ['request', 'context', 'plan', 'impact', 'approval', 'result', 'implement', 'deliver'];

/** As etapas depois da análise: quem implementa é um agente, fora desta execução. */
const AFTER_ANALYSIS: readonly StepId[] = ['implement', 'deliver'];

type AnalysisStep = Exclude<StepId, 'implement' | 'deliver'>;

const STEP_LABEL: Record<StepId, string> = {
  request: 'Pedido recebido',
  context: 'Leitura do projeto',
  plan: 'Plano',
  impact: 'Impacto técnico',
  approval: 'Aprovação',
  result: 'Análise pronta',
  implement: 'Implementação',
  deliver: 'Entrega (PR)'
};

const NATURE =
  'Esta execução analisa o pedido: o Spock lê o projeto, monta um plano e avalia o impacto técnico. Ela não escreve nem altera código por conta própria; só grava algo se propuser uma ação e você aprovar.';

/** Avisos que o motor dá em toda execução sem modelo: dizem o que ficou de fora, não que algo deu errado. */
const INFORMATIVE_LIMITATIONS = new Set(['EMBEDDINGS_NOT_READY', 'JUDGE_NOT_RUN']);

type Facts = {
  state: string;
  terminal: boolean;
  awaiting: boolean;
  planStarted: boolean;
  impactStarted: boolean;
  impactDone: boolean;
  approvalSeen: boolean;
  /** O modelo entrou em alguma etapa: o plano e o juiz só emitem evento próprio quando o modelo roda. */
  modelSeen: boolean;
};

function agentEvent(events: readonly TimelineEvent[], type: string, agentId: string): boolean {
  return events.some((event) => event.type === type && event.data.agentId === agentId);
}

function factsOf(events: readonly TimelineEvent[], state: string, result: Result): Facts {
  return {
    state,
    terminal: isTerminalState(state),
    awaiting: state === 'awaiting_approval',
    planStarted: agentEvent(events, 'agent.started', 'planning'),
    impactStarted: agentEvent(events, 'agent.started', 'architecture'),
    impactDone: agentEvent(events, 'agent.completed', 'architecture'),
    approvalSeen: events.some((event) => event.type === 'approval.required' || event.type === 'approval.auto_granted'),
    modelSeen:
      agentEvent(events, 'agent.started', 'planning') ||
      events.some((event) => event.type === 'eval.started' && event.data.kind === 'model') ||
      (result?.usage?.modelCalls ?? 0) > 0
  };
}

export function weakLimitations(limitations: readonly { code: string; message: string }[]) {
  return limitations.filter((item) => !INFORMATIVE_LIMITATIONS.has(item.code));
}

function stepsOf(facts: Facts, result: Result, request: RememberedRequest | null): StepId[] {
  const impact = request?.impact === false ? false : !(facts.terminal && !facts.impactStarted && !result?.impact);
  const approval = facts.approvalSeen || facts.awaiting || request?.requiresApproval === true;
  // O caminho até o PR aparece desde o começo, para a pessoa ver o que vem depois da análise; numa execução que parou
  // antes do fim ele não faz sentido e some.
  const afterAnalysis = !facts.terminal || isSucceededRun(facts.state);
  return ORDER.filter((id) =>
    id === 'impact' ? impact : id === 'approval' ? approval : AFTER_ANALYSIS.includes(id) ? afterAnalysis : true
  );
}

/** A etapa em que a execução está, ou em que parou se terminou antes do fim. */
function activeStep(facts: Facts, steps: readonly StepId[]): AnalysisStep {
  if (facts.awaiting) return 'approval';
  if (facts.approvalSeen) return 'result';
  if (facts.impactDone) return steps.includes('approval') ? 'approval' : 'result';
  if (facts.impactStarted) return 'impact';
  if (facts.planStarted) return 'plan';
  return 'context';
}

/**
 * O que se sabe da entrega: se a pessoa levou a análise ao agente, se o ciclo da tarefa já tem a Implementação concluída e o PR
 * que o Spock achou. Implementada implica levada ao agente.
 */
type Delivery = { handedOff: boolean; implemented: boolean; pr: TaskPullRequest | null };

const PR_STATE_LABEL: Record<string, string> = {
  draft: 'em rascunho',
  open: 'aberto',
  merged: 'mesclado',
  closed: 'fechado sem merge'
};

function afterAnalysisState(id: StepId, delivery: Delivery): JourneyState {
  const { pr, handedOff, implemented } = delivery;
  if (id === 'implement') return pr || implemented ? 'done' : handedOff ? 'current' : 'upcoming';
  if (!pr) return implemented ? 'current' : 'upcoming';
  return pr.state === 'merged' ? 'done' : pr.state === 'closed' ? 'attention' : 'current';
}

function journeyOf(facts: Facts, steps: readonly StepId[], weak: boolean, delivery: Delivery): JourneyStep[] {
  const at = steps.indexOf(activeStep(facts, steps));
  const finished = isSucceededRun(facts.state);

  return steps.map((id, index) => {
    const label = STEP_LABEL[id];
    if (id === 'request') return { id, label, state: 'done' };
    if (!facts.terminal) {
      return { id, label, state: index < at ? 'done' : index === at ? 'current' : 'upcoming' };
    }
    if (finished && AFTER_ANALYSIS.includes(id)) return { id, label, state: afterAnalysisState(id, delivery) };
    if (finished) return { id, label, state: id === 'result' && weak ? 'attention' : 'done' };
    if (index < at) return { id, label, state: 'done' };
    const stopped: JourneyState =
      facts.state === 'failed' ? 'failed' : facts.state === 'requires_intervention' ? 'attention' : 'skipped';
    if (id === 'result' || index === at) return { id, label, state: stopped };
    return { id, label, state: 'skipped' };
  });
}

type Narrative = Pick<RunGuide, 'tone' | 'headline' | 'detail' | 'live' | 'next'>;

function deliveryActions({ handedOff, pr }: Delivery): GuideActionId[] {
  if (pr) {
    if (pr.state === 'merged') return ['open-pr', 'see-pr'];
    return pr.state === 'closed' ? ['open-pr', 'show-handoff', 'see-pr'] : ['check-delivery', 'open-pr', 'see-pr'];
  }
  return handedOff ? ['find-pr', 'check-delivery', 'show-handoff'] : ['implement'];
}

function actionsOf(facts: Facts, result: Result, modelConfigured: boolean | null, delivery: Delivery): GuideActionId[] {
  if (!facts.terminal) return facts.awaiting ? ['jump-approval'] : [];
  if (!isSucceededRun(facts.state)) return ['retry', 'new-request'];
  // O gesto principal depois da análise é levar a tarefa ao agente; depois de levada, é achar o PR e conferir a entrega.
  const actions = deliveryActions(delivery);
  if (result?.impact) actions.push('see-result');
  if (!facts.modelSeen && modelConfigured !== null)
    actions.push(modelConfigured ? 'retry-with-model' : 'configure-model');
  actions.push('new-request');
  return actions;
}

function pullRequestChips(pr: TaskPullRequest): GuideChip[] {
  const state = PR_STATE_LABEL[pr.state] ?? pr.state;
  const chips: GuideChip[] = [
    {
      id: 'pr',
      label: `PR #${pr.number} ${state}`,
      tone: pr.state === 'merged' ? 'success' : pr.state === 'closed' ? 'warning' : 'neutral'
    }
  ];
  const checks = pr.checks;
  if (checks?.read && checks.total > 0) {
    chips.push(
      checks.failed > 0
        ? { id: 'checks', label: `${plural(checks.failed, 'check falhou', 'checks falharam')}`, tone: 'warning' }
        : checks.running > 0
          ? { id: 'checks', label: `${plural(checks.running, 'check rodando', 'checks rodando')}`, tone: 'neutral' }
          : { id: 'checks', label: 'Checks passaram', tone: 'success' }
    );
  }
  const reviews = pr.reviews;
  if (reviews) {
    if (reviews.changesRequested > 0) chips.push({ id: 'reviews', label: 'Mudanças pedidas', tone: 'warning' });
    else if (reviews.approved > 0)
      chips.push({ id: 'reviews', label: plural(reviews.approved, 'aprovação', 'aprovações'), tone: 'success' });
    else if (pr.state !== 'merged') chips.push({ id: 'reviews', label: 'Sem revisão ainda', tone: 'neutral' });
  }
  return chips;
}

function chipsOf(facts: Facts, result: Result, delivery: Delivery): GuideChip[] {
  if (!facts.terminal || !result) return [];
  const chips: GuideChip[] = [
    facts.modelSeen
      ? { id: 'model', label: 'Com modelo', tone: 'success' }
      : { id: 'model', label: 'Sem modelo', tone: 'neutral' }
  ];
  if (isSucceededRun(facts.state)) {
    if (delivery.pr) chips.push(...pullRequestChips(delivery.pr));
    else if (delivery.implemented) chips.push({ id: 'handoff', label: 'Implementada pelo agente', tone: 'success' });
    else if (delivery.handedOff) chips.push({ id: 'handoff', label: 'Entregue ao agente', tone: 'success' });
  }
  const executed = (result.actions ?? []).filter((action) => action.status === 'executed').length;
  // "Nada alterado" fala desta execução, que só analisa; com a tarefa já implementada por um agente ele leria como "nada foi feito".
  if (executed > 0)
    chips.push({ id: 'changes', label: plural(executed, 'ação executada', 'ações executadas'), tone: 'success' });
  else if (!delivery.implemented) chips.push({ id: 'changes', label: 'Nada alterado', tone: 'neutral' });
  if (result.evidence.length > 0)
    chips.push({ id: 'evidence', label: plural(result.evidence.length, 'trecho', 'trechos'), tone: 'neutral' });
  return chips;
}

const RUNNING: Record<AnalysisStep, { headline: string; detail: string }> = {
  request: { headline: 'O Spock recebeu o pedido', detail: 'Está preparando a execução.' },
  context: {
    headline: 'O Spock está lendo o seu projeto',
    detail:
      'Procura nos arquivos do projeto os trechos que têm relação com o pedido. Ainda não montou o plano nem avaliou nada.'
  },
  plan: {
    headline: 'O Spock está montando o plano',
    detail: 'Define as etapas da análise a partir do pedido e do que encontrou no projeto.'
  },
  impact: {
    headline: 'O Spock está avaliando o impacto técnico',
    detail:
      'Cruza o plano com as stacks e os trechos encontrados para dizer quais áreas do projeto são afetadas e onde há risco.'
  },
  approval: {
    headline: 'O Spock está preparando a sua aprovação',
    detail: 'A análise está pronta e a execução vai pausar para você decidir.'
  },
  result: {
    headline: 'O Spock está concluindo',
    detail: 'Fecha o resumo e registra o resultado.'
  }
};

function narrativeOf(
  facts: Facts,
  result: Result,
  step: AnalysisStep,
  pendingActions: number,
  weakMessages: string[]
): Narrative {
  if (facts.awaiting) {
    return {
      tone: 'info',
      live: 'waiting',
      headline: 'Aguardando a sua aprovação',
      detail:
        pendingActions > 0
          ? `A análise está pronta e o Spock propôs ${plural(pendingActions, 'ação', 'ações')}. Nada é gravado no projeto sem a sua escolha.`
          : 'A análise está pronta e pausou para você decidir. Não há ação proposta que grave arquivo: aprovar só libera a conclusão.',
      next:
        pendingActions > 0
          ? 'Marque o que o Spock pode fazer e clique em Aprovar. O que ficar sem marca não é executado.'
          : 'Clique em Aprovar para concluir a execução.'
    };
  }

  if (!facts.terminal) {
    return {
      tone: 'info',
      live: 'working',
      ...RUNNING[step],
      next: 'Nada por enquanto. A execução segue no motor mesmo que você troque de tela e fica registrada em Execuções.'
    };
  }

  const reviewResult =
    'Leia o impacto técnico e as evidências abaixo. O Spock não desenvolve a tarefa nesta execução: clique em “Implementar com o agente” para levar a análise a um agente (Claude Code, Cursor, Codex), que trabalha numa branch própria até o PR.';

  switch (facts.state) {
    case 'completed':
      return {
        tone: 'success',
        live: null,
        headline: 'Análise concluída',
        detail: 'O Spock leu o projeto, montou o plano e avaliou o impacto técnico.',
        next: reviewResult
      };
    case 'completed_with_limitations':
      return weakMessages.length === 0
        ? {
            tone: 'success',
            live: null,
            headline: 'Análise concluída',
            detail:
              '“Com limitações” aqui é um aviso do que ficou de fora (veja Limitações no fim da página), não uma falha: a análise terminou.',
            next: reviewResult
          }
        : {
            tone: 'warning',
            live: null,
            headline: 'Análise concluída, mas parte dela ficou fraca',
            detail: weakMessages.join(' '),
            next: `${reviewResult} Confira as limitações no fim da página antes de confiar no resultado.`
          };
    case 'failed':
      return {
        tone: 'danger',
        live: null,
        headline: 'O Spock não conseguiu terminar',
        detail: result?.error?.message ?? 'O motor parou antes de terminar a análise.',
        next: 'Veja o motivo abaixo e inicie o pedido de novo em Pedidos.'
      };
    case 'requires_intervention':
      return {
        tone: 'warning',
        live: null,
        headline: 'O Spock parou e precisa de você',
        detail: 'A execução não pôde seguir sozinha. As etapas abaixo mostram até onde chegou.',
        next: 'Resolva o que travou e inicie o pedido de novo em Pedidos.'
      };
    default:
      return {
        tone: 'info',
        live: null,
        headline: 'Execução cancelada',
        detail: 'A execução foi interrompida antes do fim. Nada foi gravado depois disso.',
        next: 'Se ainda precisa desta análise, inicie o pedido de novo em Pedidos.'
      };
  }
}

function changesOf(result: Result): string {
  if (!result) return 'Nada até agora. Enquanto analisa, o Spock só lê o projeto.';
  const actions = result.actions ?? [];
  const executed = actions.filter((action) => action.status === 'executed').length;
  if (executed > 0) return `${plural(executed, 'ação executada', 'ações executadas')}; veja Ações abaixo.`;
  if (actions.length > 0) return 'Nada foi gravado: as ações propostas não foram executadas.';
  return 'Nada foi alterado no seu projeto.';
}

function checksOf(facts: Facts, result: Result, request: RememberedRequest | null): RequestCheck[] {
  const checks: RequestCheck[] = [];
  const settled = facts.terminal;

  if (request) {
    if (request.useModel) {
      if (facts.modelSeen) checks.push({ id: 'model', state: 'ok', text: 'Usou o modelo, como você pediu.' });
      else if (settled)
        checks.push({
          id: 'model',
          state: 'warning',
          text: 'Você pediu o modelo, mas esta execução não registrou chamadas a ele. O plano e o impacto vieram das regras do Spock.'
        });
    } else {
      checks.push({
        id: 'model',
        state: 'info',
        text: 'Sem modelo, como você escolheu: o plano e o impacto vêm das regras do Spock. Para uma análise com modelo, marque “Usar modelo” ao iniciar o pedido.'
      });
    }
    if (request.impact && settled) {
      checks.push(
        result?.impact
          ? { id: 'impact', state: 'ok', text: 'O impacto técnico foi avaliado, como você pediu.' }
          : { id: 'impact', state: 'warning', text: 'Você pediu o impacto técnico, mas ele não foi gerado.' }
      );
    }
    if (request.requiresApproval) {
      if (facts.approvalSeen)
        checks.push({ id: 'approval', state: 'ok', text: 'Pausou para a sua aprovação, como você pediu.' });
      else if (settled)
        checks.push({
          id: 'approval',
          state: 'warning',
          text: 'Você pediu aprovação, mas a execução terminou sem pausar.'
        });
    }
  } else if (settled && !facts.modelSeen) {
    checks.push({
      id: 'model',
      state: 'info',
      text: 'Esta execução rodou sem modelo: o plano e o impacto vieram das regras do Spock.'
    });
  }
  return checks;
}

export type GuideInput = {
  events: readonly TimelineEvent[];
  state: string;
  result: Result;
  /** O pedido feito neste computador, se ainda se lembra dele. */
  request: RememberedRequest | null;
  /** Ações que esperam a decisão da pessoa. */
  pendingActions: number;
  /** Se há modelo de IA configurado; `null` enquanto o motor não respondeu. */
  modelConfigured?: boolean | null;
  /** A pessoa já levou esta análise a um agente para implementar (lembrado só neste computador). */
  handedOff?: boolean;
  /** O ciclo da tarefa já tem a Implementação concluída (o Spock leu o commit, ou o agente declarou a mudança). */
  implemented?: boolean;
  /** O que o Spock achou do PR da tarefa no que já sincronizou; `null` enquanto não procurou. */
  delivery?: ProjectTaskDelivery | null;
};

type DeliveryNarrative = Pick<Narrative, 'tone' | 'headline' | 'detail' | 'next'>;

/** Com a Implementação já concluída no ciclo, a tela diz o que foi lido e deixa de mandar levar a tarefa ao agente. */
function implementedNarrative(delivery: ProjectTaskDelivery | null): DeliveryNarrative {
  const missed =
    delivery && delivery.pullRequests.length === 0
      ? ` O Spock ainda não achou o PR da tarefa. ${delivery.limitations.join(' ')}`.trimEnd()
      : '';
  return {
    tone: 'info',
    headline: 'Implementada pelo agente: falta conferir a entrega',
    detail: `O ciclo da tarefa já tem a Implementação concluída. O Spock não escreve o código: o agente implementou na branch da tarefa e o Spock leu o que ficou registrado.${missed}`,
    next: 'Veja no ciclo abaixo o que o Spock leu e o que o agente declarou. Quando houver PR, clique em “Procurar o PR” e confira a entrega: o Spock revisa as alterações da branch antes de você aprovar. O merge é sempre seu.'
  };
}

/** Depois da entrega ao agente, a frase do momento deixa de ser "análise concluída" e passa a ser "falta conferir". */
function handedOffNarrative(delivery: ProjectTaskDelivery | null): DeliveryNarrative {
  const missed =
    delivery && delivery.pullRequests.length === 0
      ? ` O Spock ainda não achou o PR da tarefa. ${delivery.limitations.join(' ')}`.trimEnd()
      : '';
  return {
    tone: 'info',
    headline: 'Entregue ao agente: falta conferir a entrega',
    detail: `A análise terminou e o pedido foi levado ao agente. O Spock não vê o que o agente faz no editor ou no terminal: ele só reconhece o PR depois que o GitHub o sincroniza.${missed}`,
    next: 'Quando o agente avisar que terminou, clique em “Procurar o PR”. Com o PR achado, confira a entrega: o Spock revisa as alterações da branch antes de você aprovar. O merge é sempre seu.'
  };
}

function pullRequestNarrative(pr: TaskPullRequest): DeliveryNarrative {
  const next = 'Confira a entrega antes de aprovar o PR no GitHub. O merge é sempre seu.';
  switch (pr.state) {
    case 'merged':
      return {
        tone: 'success',
        headline: `PR #${pr.number} mesclado: tarefa entregue`,
        detail: 'O agente abriu o PR e ele já foi mesclado. O Spock só lê o que o GitHub sincronizou.',
        next: 'Nada a fazer aqui. Abra o PR se quiser ver o que entrou.'
      };
    case 'closed':
      return {
        tone: 'warning',
        headline: `PR #${pr.number} foi fechado sem merge`,
        detail: 'O PR da tarefa foi fechado sem ser mesclado. O trabalho do agente não entrou no projeto.',
        next: 'Abra o PR para ver o motivo, ou entregue a tarefa ao agente de novo.'
      };
    case 'draft':
      return {
        tone: 'info',
        headline: `PR #${pr.number} em rascunho: o agente ainda não terminou`,
        detail: 'O agente abriu o PR como rascunho. Quando ele o marcar como pronto, confira a entrega.',
        next
      };
    default:
      return {
        tone: 'info',
        headline: `PR #${pr.number} aberto: falta conferir e mesclar`,
        detail: 'O agente abriu o PR da tarefa. O Spock mostra o que o GitHub sincronizou: checks e revisões.',
        next
      };
  }
}

export function deriveGuide({
  events,
  state,
  result,
  request,
  pendingActions,
  modelConfigured = null,
  handedOff = false,
  implemented = false,
  delivery = null
}: GuideInput): RunGuide {
  const facts = factsOf(events, state, result);
  const steps = stepsOf(facts, result, request);
  const weakMessages = weakLimitations(result?.limitations ?? []).map((item) => item.message);
  const step = activeStep(facts, steps);
  const finished = isSucceededRun(facts.state);
  // Um PR achado vale como entrega mesmo que a pessoa não tenha copiado o pedido por aqui (o agente pode ter sido aberto antes).
  const pr = finished ? (delivery?.pullRequests[0] ?? null) : null;
  const known: Delivery = {
    handedOff: finished && (handedOff || implemented || pr !== null),
    implemented: finished && implemented,
    pr
  };

  return {
    ...narrativeOf(facts, result, step, pendingActions, weakMessages),
    ...(pr
      ? pullRequestNarrative(pr)
      : known.implemented
        ? implementedNarrative(delivery)
        : known.handedOff
          ? handedOffNarrative(delivery)
          : {}),
    actions: actionsOf(facts, result, modelConfigured, known),
    chips: chipsOf(facts, result, known),
    nature: NATURE,
    changes: changesOf(result),
    journey: journeyOf(facts, steps, weakMessages.length > 0, known),
    checks: checksOf(facts, result, request)
  };
}
