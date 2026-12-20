import type {
  AgentActivity,
  ProjectTaskDelivery,
  TaskPullRequest,
  TimelineEvent,
  WorkflowSnapshot
} from '@/shared/schema';
import type { RememberedRequest } from '@/shared/utils';

export type RunResult = WorkflowSnapshot['result'];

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
  | 'answer-questions'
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

export type AnalysisStep = Exclude<StepId, 'implement' | 'deliver'>;

export type Facts = {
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

export type AgentPullRequest = NonNullable<AgentActivity['pullRequest']>;

/**
 * O que se sabe da entrega: se a pessoa levou a análise ao agente, se o ciclo da tarefa já tem a Implementação concluída e o PR
 * que o Spock achou. Implementada implica levada ao agente.
 */
export type Delivery = {
  handedOff: boolean;
  implemented: boolean;
  pr: TaskPullRequest | null;
  /** O que o motor soube do agente (git, PR da branch, avisos); `null` quando ninguém trabalhou ou o motor ainda não respondeu. */
  agent: AgentActivity | null;
  /** O PR que o motor achou pela branch quando o Spock ainda não o sincronizou: só vale sem `pr`. */
  agentPr: AgentPullRequest | null;
  /** Perguntas obrigatórias da tarefa sem resposta: com alguma, a tela não oferece levar a tarefa ao agente (o motor também recusa). */
  blockedQuestions?: number;
};

export type Narrative = Pick<RunGuide, 'tone' | 'headline' | 'detail' | 'live' | 'next'>;

export type DeliveryNarrative = Pick<Narrative, 'tone' | 'headline' | 'detail' | 'next'>;

export type GuideInput = {
  events: readonly TimelineEvent[];
  state: string;
  result: RunResult;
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
  /** O que o motor soube do agente da tarefa, mesmo rodando fora do aplicativo; `null` enquanto não respondeu. */
  agent?: AgentActivity | null;
  /** Quantas perguntas obrigatórias da tarefa seguem sem resposta (tarefa impedida); zero ou ausente quando está liberada ou não foi avaliada. */
  blockedQuestions?: number;
};
