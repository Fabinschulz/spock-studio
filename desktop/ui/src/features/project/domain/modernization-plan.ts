import type { ProjectModernization } from '@/shared/schema';
import type { Tone } from '@mariliz/ui-kit';

export type PlanLifecycle = 'not-created' | 'preparing' | 'awaiting-approval' | 'approved';

export type VersionFinding = ProjectModernization['versions'][number];

export const PLAN_LIFECYCLE: Record<
  PlanLifecycle,
  { label: string; tone: Tone; hint: string }
> = {
  'not-created': {
    label: 'Não criado',
    tone: 'neutral',
    hint: 'Ainda não há plano gravado. Peça um ao seu agente.'
  },
  preparing: {
    label: 'Em preparação',
    tone: 'warning',
    hint: 'O plano existe, mas o Spock ainda não confere todas as verificações.'
  },
  'awaiting-approval': {
    label: 'Aguardando aprovação',
    tone: 'info',
    hint: 'Há passos para você aprovar ou recusar.'
  },
  approved: {
    label: 'Aprovado',
    tone: 'success',
    hint: 'Todos os passos do plano já foram decididos.'
  }
};

/** Estado do plano a partir só dos dados que o motor já devolve. */
export function planLifecycle(modernization: ProjectModernization): PlanLifecycle {
  const { plan } = modernization;
  if (!plan) return 'not-created';
  if (!plan.valid) return 'preparing';
  const waiting = plan.steps.some((step) => {
    const status = modernization.steps.find((state) => state.stepId === step.id)?.status ?? 'pending';
    return status === 'pending' || status === 'changed';
  });
  return waiting ? 'awaiting-approval' : 'approved';
}

export function versionSummary(versions: readonly VersionFinding[]) {
  let unsupported = 0;
  let legacySupported = 0;
  let partial = 0;
  for (const version of versions) {
    if (version.status === 'end-of-life') unsupported += 1;
    else if (version.status === 'maintenance') legacySupported += 1;
    else if (version.status === 'partial') partial += 1;
  }
  return { total: versions.length, unsupported, legacySupported, partial };
}

/** Tom e ícone do selo de suporte: o rótulo vem do motor (`statusLabel`). */
export function supportTone(status: string): Tone {
  switch (status) {
    case 'end-of-life':
    case 'incompatible':
      return 'danger';
    case 'maintenance':
    case 'partial':
    case 'preview':
    case 'unknown':
      return 'warning';
    case 'current':
    case 'supported':
      return 'success';
    default:
      return 'neutral';
  }
}

export function scopeLabel(root: string): string {
  return root === '' || root === '.' ? 'raiz' : root;
}

export function upgradePath(finding: VersionFinding): string {
  return [finding.cycle, ...finding.hops.map((hop) => hop.to)].join(' → ');
}
