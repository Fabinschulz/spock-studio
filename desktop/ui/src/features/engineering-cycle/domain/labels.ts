import type { Tone } from '@/shared/components';

import type { StageId, StageState } from './cycle-stages';
import type { Origin } from './delivery-result-types';
import type { ExecutionActorId, ExecutionActorState, ExecutionStatus } from './execution-panel';

export const STAGE_TITLE: Record<StageId, string> = {
  demand: 'Demanda',
  planning: 'Planejamento',
  engineering: 'Engenharia',
  quality: 'Qualidade',
  pullRequest: 'Pull request',
  qa: 'QA',
  delivery: 'Entrega'
};

/** O que cada etapa responde, em uma frase: aparece sob o título para a pessoa saber o que procurar ali. */
export const STAGE_QUESTION: Record<StageId, string> = {
  demand: 'O que foi pedido e se o Spock consegue lê-lo por inteiro.',
  planning: 'Como a tarefa foi classificada, planejada e aprovada.',
  engineering: 'O que o agente recebeu, onde trabalha e o que o Spock viu de fato.',
  quality: 'O que foi medido sobre a mudança e o que ainda ninguém mede.',
  pullRequest: 'O pull request como o provedor o mostra. Aprovar e mesclar acontecem lá.',
  qa: 'O que precisa ser validado na interface e o que já foi validado.',
  delivery: 'A sua decisão sobre a avaliação do Spock, as iterações e as lições.'
};

export const STAGE_STATE_LABEL: Record<StageState, string> = {
  pending: 'Pendente',
  in_progress: 'Em andamento',
  done: 'Concluída',
  blocked: 'Bloqueada',
  dismissed: 'Dispensada',
  failed: 'Falhou',
  no_data: 'Sem dado'
};

export const STAGE_STATE_TONE: Record<StageState, Tone> = {
  pending: 'neutral',
  in_progress: 'info',
  done: 'success',
  blocked: 'warning',
  dismissed: 'neutral',
  failed: 'danger',
  no_data: 'warning'
};

export const EXECUTION_STATUS_LABEL: Record<ExecutionStatus, string> = {
  waiting: 'Aguardando',
  running: 'Em andamento',
  attention: 'Atenção necessária',
  blocked: 'Bloqueada',
  failed: 'Falhou',
  done: 'Concluída'
};

export const EXECUTION_STATUS_TONE: Record<ExecutionStatus, Tone> = {
  waiting: 'neutral',
  running: 'info',
  attention: 'warning',
  blocked: 'warning',
  failed: 'danger',
  done: 'success'
};

/** Quem trabalha no ciclo, como a pessoa os conhece. */
export const EXECUTION_ACTOR_TITLE: Record<ExecutionActorId, string> = {
  engine: 'Spock',
  agent: 'Agente',
  person: 'Você'
};

/** A vez de quem, em uma frase: "Vez do agente". */
export const EXECUTION_TURN_TEXT: Record<ExecutionActorId, string> = {
  engine: 'Vez do Spock',
  agent: 'Vez do agente',
  person: 'Vez sua'
};

export const EXECUTION_ACTOR_STATE_LABEL: Record<ExecutionActorState, string> = {
  now: 'É a vez',
  waiting: 'Aguardando',
  done: 'Concluído',
  none: 'Sem passos'
};

export const EXECUTION_ACTOR_STATE_TONE: Record<ExecutionActorState, Tone> = {
  now: 'info',
  waiting: 'neutral',
  done: 'success',
  none: 'neutral'
};

/** Quem alimenta o passo (`readiness.feed` do motor), em palavras. */
export const FEED_TEXT: Record<string, string> = {
  spock_observes: 'O Spock lê o registro',
  agent_declares: 'O agente declara',
  person_decides: 'A pessoa decide',
  no_producer: 'Ninguém produz isto ainda'
};

export const ARTIFACT_LABEL: Record<string, string> = {
  ticket_snapshot: 'Retrato do ticket',
  context_package: 'Contexto entregue',
  feasibility_assessment: 'Viabilidade',
  knowledge_refs: 'Conhecimento consultado',
  impact_map: 'Mapa de impacto',
  risk_assessment: 'Risco',
  technical_plan: 'Plano técnico',
  plan_approval: 'Aprovação do plano',
  task_environment: 'Ambiente da tarefa',
  change_set: 'Mudança',
  test_report: 'Testes',
  review_report: 'Revisão de código',
  judge_verdict: 'Parecer dos juízes',
  eval_report: 'Evals',
  delivery_evaluation: 'Avaliação da entrega',
  pull_request: 'Pull request',
  qa_handoff: 'Passagem para o QA',
  qa_report: 'Relatório do QA',
  agent_handoff: 'Tarefa levada ao agente',
  attachment_insight: 'Anexo do ticket lido'
};

export const ACTOR_TEXT: Record<string, string> = {
  engine: 'o Spock',
  agent: 'o agente',
  person: 'você'
};

/** Depois de "Declarado": a preposição já vem contraída. */
export const DECLARED_BY_TEXT: Record<string, string> = {
  engine: 'pelo Spock',
  agent: 'pelo agente',
  person: 'por você'
};

/** De onde veio cada dado do painel de resultado, na ordem de confiança: o que o Spock viu vale mais que o que o agente disse. */
export const ORIGIN_LABEL: Record<Origin, string> = {
  observed: 'Visto pelo Spock',
  declared: 'Declarado pelo agente',
  not_run: 'Não executado',
  not_applicable: 'Não se aplica',
  no_data: 'Sem dado'
};

export const ORIGIN_TONE: Record<Origin, Tone> = {
  observed: 'info',
  declared: 'warning',
  not_run: 'warning',
  not_applicable: 'neutral',
  no_data: 'warning'
};

/** O que o selo quer dizer, para a dica: a origem sem o limite do indicador não basta. */
export const ORIGIN_MEANING: Record<Origin, string> = {
  observed: 'Visto pelo Spock: ele leu o registro (git, execução autorizada ou avaliação), não só ouviu dizer.',
  declared: 'Declarado pelo agente: quem executou afirmou, e o Spock não conferiu.',
  not_run: 'Não executado: o Spock não viu nenhuma execução.',
  not_applicable: 'Não se aplica: o passo foi dispensado para esta tarefa.',
  no_data: 'Sem dado: o motor não tem este dado (ainda).'
};
