import type { CauseKind, DecisionKind } from '@/shared/schema/delivery-decision';

export const DECISION_LABEL: Record<DecisionKind, string> = {
  approve_evaluation: 'Avaliação aprovada',
  request_changes: 'Alterações pedidas',
  reject: 'Implementação rejeitada'
};

export const CAUSE_LABEL: Record<CauseKind, string> = {
  context: 'Contexto',
  planning: 'Planejamento',
  execution: 'Execução',
  validation: 'Validação',
  undetermined: 'Indeterminada'
};

export const CAUSE_HINT: Record<CauseKind, string> = {
  context: 'o pedido chegou ao agente sem o que ele precisava saber',
  planning: 'o plano não previa o que a entrega precisava',
  execution: 'o plano estava certo e o código não o cumpriu',
  validation: 'faltou conferir (testes, revisão ou juízes) antes de entregar',
  undetermined: 'nenhum indicador mediu isto: o Spock não adivinha a causa'
};

export const START_BASIS_LABEL = {
  cause: 'a causa classificada',
  person: 'a sua escolha',
  default: 'o padrão de rejeição (refazer a implementação)',
  none: 'nenhuma: sem causa determinada e sem passo escolhido, nada é reaberto'
} as const;

export const LAYER_LABEL: Record<string, string> = {
  task_memory: 'Memória da tarefa',
  project_memory: 'Memória do projeto',
  engineering_lesson: 'Lição de engenharia',
  agent_learning: 'Aprendizado de agente',
  configuration_change: 'Mudança de configuração',
  harness_policy: 'Política do Harness'
};

export const LESSON_STATE_LABEL: Record<string, string> = {
  proposed: 'Proposta',
  evaluated: 'Avaliada',
  versioned: 'Versionada',
  promoted: 'Promovida',
  rejected: 'Rejeitada'
};

export const LESSON_STATE_TONE: Record<string, 'neutral' | 'info' | 'success' | 'warning' | 'danger'> = {
  proposed: 'neutral',
  evaluated: 'info',
  versioned: 'info',
  promoted: 'success',
  rejected: 'danger'
};

export const VERDICT_LABEL: Record<string, string> = {
  no_eval_available: 'Sem eval que cubra esta camada',
  baseline_recorded: 'Referência registrada; falta a leitura depois',
  unchanged: 'Mesma execução: nada mudou entre as leituras',
  not_comparable: 'As leituras não medem a mesma coisa',
  no_regression: 'Sem regressão entre as duas leituras',
  regressed: 'Regrediu',
  not_applicable: 'Não se aplica (só vale para a tarefa)'
};

export const REOPEN_RESULT_LABEL: Record<string, string> = {
  reopened: 'Reaberto',
  already_pending: 'Já estava pendente',
  dismissed: 'Dispensado pela política'
};

export function formatWhen(iso: string): string {
  const date = new Date(iso);
  return Number.isNaN(date.getTime()) ? iso : date.toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' });
}

/** Um item por linha: o que tem barra ou ponto é arquivo; o resto é um critério do ticket. */
export function parseEvidence(text: string) {
  return text
    .split('\n')
    .map((line) => line.trim())
    .filter((line) => line.length > 0)
    .map((ref) => ({ kind: /[/\\.]/.test(ref) ? ('file' as const) : ('criterion' as const), ref }));
}
