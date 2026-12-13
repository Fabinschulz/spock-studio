import type { Tone } from '@/shared/components';
import type { BootRecord, BootResult, bootListSchema } from '@/shared/schema';
import type { z } from 'zod';

export type BootListItem = z.infer<typeof bootListSchema>['boots'][number];

export const OUTCOME_LABEL: Record<BootResult['outcome'], string> = {
  answered: 'Consultado',
  prepared: 'Preparado',
  handoff: 'Pronto para continuar',
  needsClarification: 'Preciso de uma escolha',
  needsInput: 'Falta algo',
  unsupported: 'Fora do que o Spock faz agora',
  failed: 'Não deu certo'
};

const STATE_LABEL: Record<BootRecord['state'], string> = {
  created: 'Começando',
  interpreting: 'Entendendo o pedido',
  awaitingClarification: 'Esperando sua escolha',
  preparing: 'Preparando',
  planned: 'Planejado',
  executing: 'Em andamento',
  completed: 'Concluído',
  failed: 'Não deu certo',
  cancelled: 'Cancelado',
  interrupted: 'Interrompido'
};

const OUTCOME_TONE: Record<BootResult['outcome'], Tone> = {
  answered: 'success',
  prepared: 'success',
  handoff: 'success',
  needsClarification: 'info',
  needsInput: 'warning',
  unsupported: 'warning',
  failed: 'danger'
};

/** Um Boot que terminou fala pelo resultado; os outros, pelo estado em que o motor os deixou. */
export function listedLabel(item: Pick<BootListItem, 'state' | 'outcome'>): string {
  const finished = item.state === 'completed' || item.state === 'awaitingClarification';
  return finished && item.outcome ? OUTCOME_LABEL[item.outcome] : STATE_LABEL[item.state];
}

export function listedTone(item: Pick<BootListItem, 'state' | 'outcome'>): Tone {
  switch (item.state) {
    case 'completed':
    case 'awaitingClarification':
      return item.outcome ? OUTCOME_TONE[item.outcome] : 'neutral';
    case 'interrupted':
      return 'warning';
    case 'failed':
      return 'danger';
    case 'cancelled':
      return 'neutral';
    default:
      return 'info';
  }
}

/** Quem decide é o motor: ele recusa retomar o que não tem plano e o que já foi recuperado. */
export function canResume(item: Pick<BootListItem, 'resumable'>): boolean {
  return item.resumable;
}

/**
 * Rótulo de relação na timeline da Home: retomada de Boot interrompido, ou continuação do 2º turno em diante.
 * Sem anexos — só o chip de relação.
 */
export function turnRelationLabel(input: {
  recoversBootId?: string | null;
  /** Índice 0-based entre mensagens de assistente com bootId na conversa. */
  bootTurnIndex: number;
}): 'Retomada' | 'Continuação' | null {
  if (input.recoversBootId) return 'Retomada';
  if (input.bootTurnIndex >= 1) return 'Continuação';
  return null;
}

const PROVIDER_LABEL: Record<string, string> = { jira: 'Jira', github: 'GitHub' };

export const providerLabel = (source: string): string => PROVIDER_LABEL[source] ?? source;
