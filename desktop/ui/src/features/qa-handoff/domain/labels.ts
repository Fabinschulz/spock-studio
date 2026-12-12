import type { Tone } from '@/shared/components/ui';
import type { ChecklistStatus, HandoffOrigin } from '@/shared/schema';

const STATUS: Record<ChecklistStatus, { label: string; tone: Tone }> = {
  ok: { label: 'Pronto', tone: 'success' },
  missing: { label: 'Falta', tone: 'danger' },
  not_verified: { label: 'Não deu para conferir', tone: 'warning' },
  not_applicable: { label: 'Não se aplica', tone: 'neutral' }
};

export function statusChip(status: ChecklistStatus): { label: string; tone: Tone } {
  return STATUS[status];
}

/** De onde saiu o cenário: o texto de quem escreveu o ticket ou o pedido, ou só a tela que a mudança tocou. Nunca um modelo. */
const ORIGIN: Record<HandoffOrigin, string> = {
  ticket_criterion: 'Critério do ticket',
  brief_criterion: 'Critério do pedido ao agente',
  route_smoke: 'Abrir a tela (detectado pela rota)'
};

export function originLabel(origin: HandoffOrigin): string {
  return ORIGIN[origin];
}

export const ENVIRONMENT_LABEL: Record<string, string> = {
  local: 'Local (a aplicação rodando a partir da worktree)',
  development: 'Desenvolvimento',
  staging: 'Homologação'
};

export function environmentLabel(kind: string): string {
  return ENVIRONMENT_LABEL[kind] ?? kind;
}
