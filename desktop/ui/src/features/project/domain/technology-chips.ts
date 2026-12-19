import type { Compatibility, TechnologyProfile } from '@/shared/schema';
import type { Tone } from '@mariliz/ui-kit';

type SupportStatus = Compatibility['modules'][number]['status'];

export interface TechnologyChip {
  id: string;
  name: string;
  version: string | null;
  /** Nulo quando o catálogo de versões não cobre a tecnologia: sem leitura, não há o que dizer. */
  support: { label: string; tone: Tone } | null;
}

/** Do pior para o melhor: uma tecnologia em duas pastas mostra a situação que mais merece olhar. */
const WORST_FIRST: readonly SupportStatus[] = [
  'incompatible',
  'end-of-life',
  'maintenance',
  'partial',
  'preview',
  'unknown',
  'supported',
  'current'
];

const TONE: Record<SupportStatus, Tone> = {
  incompatible: 'danger',
  'end-of-life': 'danger',
  maintenance: 'warning',
  partial: 'warning',
  preview: 'warning',
  unknown: 'neutral',
  supported: 'success',
  current: 'success'
};

export function technologyChips(profile: TechnologyProfile, compatibility: Compatibility | null): TechnologyChip[] {
  return profile.technologies.map((technology) => {
    const modules = (compatibility?.modules ?? []).filter((module) => module.technologyId === technology.id);
    const worst = [...modules].sort((a, b) => WORST_FIRST.indexOf(a.status) - WORST_FIRST.indexOf(b.status))[0];
    return {
      id: technology.id,
      name: technology.name,
      version: technology.versions[0] ?? null,
      support: worst ? { label: worst.statusLabel, tone: TONE[worst.status] } : null
    };
  });
}
