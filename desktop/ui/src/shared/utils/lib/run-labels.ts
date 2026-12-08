const KIND_LABEL: Record<string, string> = {
  apply: 'Configuração aplicada',
  validate: 'Validação',
  revert: 'Reversão',
  workflow: 'Pedido de engenharia',
  agent: 'Pedido a um agente de IA',
  security: 'Correção de segurança',
  idea: 'Da ideia ao projeto',
  infrastructure: 'Arquivos de infraestrutura',
  assistant: 'Pergunta ao assistente',
  investigation: 'Investigação de gestão',
  routine: 'Rotina',
  assessment: 'Avaliação do sistema'
};

export function runKindLabel(kind: string): string {
  return KIND_LABEL[kind] ?? kind;
}

const ACTION_STATUS_LABEL: Record<string, string> = {
  executed: 'executada',
  skipped: 'não aprovada, nada foi gravado',
  conflict: 'não gravada: já existe um arquivo diferente neste caminho',
  failed: 'não foi possível executar',
  approved: 'aprovada, aguardando a execução',
  proposed: 'proposta'
};

export function actionStatusLabel(status: string): string {
  return ACTION_STATUS_LABEL[status] ?? status;
}

/** Quem decidiu a ação: o motor grava `person` ou `rule` (com o identificador da regra); nulo enquanto ninguém decidiu. */
export function approvalOriginLabel(approvedBy: string | null, ruleId: string | null): string | null {
  if (approvedBy === 'person') return 'aprovada por você';
  if (approvedBy === 'rule')
    return ruleId ? `aprovada pela regra "sempre permitir" ${ruleId}` : 'aprovada por uma regra "sempre permitir"';
  return null;
}

// O motor grava o resultado da verificação com o nome do enum (Passed, NotRun...): a comparação ignora maiúsculas.
const EVAL_STATUS_LABEL: Record<string, string> = {
  passed: 'aprovada',
  failed: 'reprovada',
  blocked: 'bloqueada',
  notrun: 'não executada'
};

export function evalStatusLabel(status: string): string {
  return EVAL_STATUS_LABEL[status.toLowerCase()] ?? status;
}

export function runEffectLabel(run: { kind: string; changesApplied: boolean; reverted: boolean }): string {
  if (run.reverted) return 'revertida depois';
  if ((run.kind === 'apply' || run.kind === 'workflow') && run.changesApplied) return 'alterações aplicadas';
  return '';
}
