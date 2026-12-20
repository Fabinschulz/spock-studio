import type { ReadinessQuestion, ReadinessSpecState, ReadinessTicketState, TaskReadinessState } from '@/shared/schema';

export const STATE_LABEL: Record<TaskReadinessState, string> = {
  blocked: 'Impedida',
  implementable: 'Implementável',
  no_impact: 'Sem impacto detectado',
  not_assessed: 'Ainda não avaliada'
};

export const STATE_TONE: Record<TaskReadinessState, 'danger' | 'success' | 'neutral' | 'warning'> = {
  blocked: 'danger',
  implementable: 'success',
  no_impact: 'neutral',
  not_assessed: 'warning'
};

export const OWNER_LABEL: Record<string, string> = {
  analyst: 'Analista',
  customer: 'Cliente',
  documentation: 'Documentação',
  system_owner: 'Time dono do sistema',
  other: 'Outra fonte'
};

export const SOURCE_OPTIONS = ['analyst', 'customer', 'documentation', 'system_owner', 'other'] as const;

export const STATUS_LABEL: Record<ReadinessQuestion['status'], string> = {
  open: 'Aberta',
  answered: 'Respondida',
  dismissed: 'Dispensada',
  resolved: 'Resolvida pelo ticket'
};

export const TRIGGER_LABEL: Record<string, string> = {
  initial: 'Primeira avaliação',
  reevaluate: 'Nova avaliação',
  answer: 'Resposta registrada',
  dismiss: 'Pergunta dispensada',
  model: 'Perguntas do modelo',
  merge: 'Respostas feitas ao mesmo tempo, juntadas'
};

export const ORIGIN_LABEL: Record<ReadinessQuestion['origin'], string> = {
  rule: 'Por regra do Spock',
  model: 'Sugerida pelo modelo'
};

export function ownersLabel(owners: readonly string[]): string {
  const names = owners.map((owner) => OWNER_LABEL[owner] ?? owner);
  return names.length === 0 ? 'Sem dado' : names.join(', ');
}

export function formatMoment(iso: string): string {
  const date = new Date(iso);
  return Number.isNaN(date.getTime())
    ? 'Sem dado'
    : date.toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' });
}

/** Onde está a spec da tarefa, em uma frase. O motivo do motor já diz o que fazer quando algo não saiu. */
export function specLine(spec: ReadinessSpecState): string {
  if (spec.state === 'recorded')
    return `Spec da tarefa: ${spec.rounds === 1 ? '1 rodada gravada' : `${spec.rounds} rodadas gravadas`} e commitada na branch (${spec.path ?? 'Sem dado'}). Viaja no pull request.`;
  return `Spec da tarefa: ${spec.reason ?? 'Sem dado'}`;
}

/** O que já foi dito ao ticket sobre a rodada atual, e por que o botão não aparece quando não há ticket. */
export function ticketLine(ticket: ReadinessTicketState): string {
  if (ticket.state === 'registered')
    return `Ticket: rodada ${ticket.round ?? 'Sem dado'} registrada${ticket.at ? ` em ${formatMoment(ticket.at)}` : ''}.`;
  if (ticket.state === 'sending') return 'Ticket: o envio não terminou; confira o ticket antes de tentar de novo.';
  if (ticket.state === 'failed') return 'Ticket: o envio falhou.';
  if (!ticket.available) return `Ticket: ${ticket.unavailable ?? 'Sem dado'}`;
  return 'Ticket: ainda não registrado. Você decide se o Spock deixa um comentário, depois de ver o texto.';
}
