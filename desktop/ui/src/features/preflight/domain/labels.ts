import type { Tone } from '@/shared/components/ui';
import type { PreflightStatus, PreflightTarget } from '@/shared/schema';

const STATUS: Record<PreflightStatus, { label: string; tone: Tone }> = {
  ok: { label: 'Pronto', tone: 'success' },
  missing: { label: 'Falta', tone: 'danger' },
  not_verified: { label: 'Não deu para conferir', tone: 'warning' },
  not_applicable: { label: 'Não se aplica', tone: 'neutral' }
};

export function statusChip(status: PreflightStatus): { label: string; tone: Tone } {
  return STATUS[status];
}

const TARGET_ACTION: Record<PreflightTarget, string> = {
  connections: 'Abrir Serviços',
  agents: 'Abrir Agentes',
  models: 'Abrir Modelos',
  harness: 'Abrir o Harness do projeto'
};

export function targetAction(target: PreflightTarget): string {
  return TARGET_ACTION[target];
}
