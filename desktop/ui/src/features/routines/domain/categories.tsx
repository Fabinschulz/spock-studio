import type { RoutineStepOption, RoutineTemplate } from '@/shared/schema';
import type { Tone } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';
import {
  ChartBarIcon,
  CodeIcon,
  DatabaseIcon,
  FolderIcon,
  PlugIcon,
  ServerIcon,
  ShieldCheckIcon,
  SparkIcon,
  TargetIcon
} from '@mariliz/ui-kit';

/** Domínio do Boot: a categoria do modelo vem da capacidade real do catálogo, não de texto inventado. */
export type RoutineCategoryId =
  'engineering' | 'management' | 'platform' | 'infrastructure' | 'standards' | 'ideas' | 'ai' | 'connections' | 'other';

export type RoutineCategory = {
  id: RoutineCategoryId;
  label: string;
  icon: ReactNode;
  /** Tinta do ícone no cartão: só categorias com identidade própria saem do neutro. */
  tone: Tone;
};

const CATEGORY_META: Record<RoutineCategoryId, Omit<RoutineCategory, 'id'>> = {
  engineering: { label: 'Engenharia', icon: <CodeIcon fontSize="inherit" />, tone: 'info' },
  management: { label: 'Gestão', icon: <ChartBarIcon fontSize="inherit" />, tone: 'warning' },
  platform: { label: 'Plataforma', icon: <ShieldCheckIcon fontSize="inherit" />, tone: 'success' },
  infrastructure: { label: 'Infraestrutura', icon: <ServerIcon fontSize="inherit" />, tone: 'info' },
  standards: { label: 'Padrões', icon: <TargetIcon fontSize="inherit" />, tone: 'warning' },
  ideas: { label: 'Ideias', icon: <SparkIcon fontSize="inherit" />, tone: 'info' },
  ai: { label: 'IA', icon: <SparkIcon fontSize="inherit" />, tone: 'info' },
  connections: { label: 'Conexões', icon: <PlugIcon fontSize="inherit" />, tone: 'success' },
  other: { label: 'Outros', icon: <FolderIcon fontSize="inherit" />, tone: 'neutral' }
};

const KNOWN = new Set<string>(Object.keys(CATEGORY_META));

/** Domínio da capacidade; se o catálogo não trouxer, usa o prefixo do id (`engineering.xxx` → engineering). */
export function categoryIdOf(capabilityId: string, domain?: string): RoutineCategoryId {
  const raw = (domain?.trim() || capabilityId.split('.')[0] || '').toLowerCase();
  return KNOWN.has(raw) ? (raw as RoutineCategoryId) : 'other';
}

export function categoryOf(id: RoutineCategoryId): RoutineCategory {
  return { id, ...CATEGORY_META[id] };
}

/** Categoria de um modelo: domínio do primeiro passo, resolvido pelo catálogo de passos. */
export function templateCategory(
  template: RoutineTemplate,
  stepsByCapability: ReadonlyMap<string, RoutineStepOption>
): RoutineCategory {
  const first = template.steps[0];
  if (!first) return categoryOf('other');
  const option = stepsByCapability.get(first.capabilityId);
  return categoryOf(categoryIdOf(first.capabilityId, option?.domain));
}

export type TemplateGroup = {
  category: RoutineCategory;
  templates: RoutineTemplate[];
};

/** Agrupa modelos pela categoria; a ordem das categorias segue a primeira aparição. */
export function groupTemplates(
  templates: readonly RoutineTemplate[],
  steps: readonly RoutineStepOption[]
): TemplateGroup[] {
  const byCapability = new Map(steps.map((step) => [step.capabilityId, step]));
  const groups = new Map<RoutineCategoryId, TemplateGroup>();
  for (const template of templates) {
    const category = templateCategory(template, byCapability);
    const group = groups.get(category.id) ?? { category, templates: [] };
    group.templates.push(template);
    groups.set(category.id, group);
  }
  return [...groups.values()];
}

/** Nomes dos passos de um modelo, na ordem, a partir do catálogo. */
export function stepNames(
  template: RoutineTemplate,
  stepsByCapability: ReadonlyMap<string, RoutineStepOption>
): string[] {
  return template.steps.map((step) => stepsByCapability.get(step.capabilityId)?.name ?? step.capabilityId);
}

/** Ícone de domínio para um cartão de rotina salva (primeiro passo). */
export function routineIcon(
  capabilityId: string | undefined,
  stepsByCapability: ReadonlyMap<string, RoutineStepOption>
): ReactNode {
  if (!capabilityId) return <DatabaseIcon fontSize="inherit" />;
  const option = stepsByCapability.get(capabilityId);
  return categoryOf(categoryIdOf(capabilityId, option?.domain)).icon;
}

/** Tinta do ícone de domínio para um cartão de rotina salva. */
export function routineTone(
  capabilityId: string | undefined,
  stepsByCapability: ReadonlyMap<string, RoutineStepOption>
): Tone {
  if (!capabilityId) return 'neutral';
  const option = stepsByCapability.get(capabilityId);
  return categoryOf(categoryIdOf(capabilityId, option?.domain)).tone;
}
