import type { AppIconName } from '@/shared/components';

/**
 * O perfil de utilização é a preferência de visualização da pessoa neste computador: decide o que o menu mostra e a ordem
 * das sugestões. Não é identidade nem autorização: nada que o Spock permite ou recusa olha para ele, e por isso ele mora só
 * na tela, fora do motor.
 */
export type UsageProfileId = 'engineering' | 'quality' | 'management';

/** A ordem canônica: a seleção é guardada e mostrada sempre nela, venha na ordem que vier. */
export const USAGE_PROFILE_IDS: readonly UsageProfileId[] = ['engineering', 'quality', 'management'];

/** Os tipos de conexão do hub: serviço (Jira, GitHub), nuvem e modelo de IA. */
export type ConnectionKind = 'service' | 'cloud' | 'model';

export interface UsageProfile {
  id: UsageProfileId;
  label: string;
  icon: AppIconName;
  /** O que a pessoa faz com o perfil, numa linha: é o que o cartão mostra. */
  summary: string;
  /** Para quem é, em uma frase. */
  audience: string;
  /** O que o perfil põe à mão, mostrado só quando a pessoa pede o detalhe: exemplos, não uma lista de permissões. */
  resources: readonly string[];
  /** A ordem dos atalhos da conversa (ids de QUICK_STARTS). Os que não estão aqui vêm depois, na ordem de sempre. */
  quickStarts: readonly string[];
  /** As conexões que vêm primeiro na configuração guiada: tipo inteiro (`cloud`) ou um provedor (`service:jira`). */
  connections: readonly string[];
}

export const USAGE_PROFILES: readonly UsageProfile[] = [
  {
    id: 'engineering',
    label: 'Engenharia',
    icon: 'engineering',
    summary: 'Código, arquitetura e agentes que implementam e revisam junto com você.',
    audience: 'Para desenvolvedores, arquitetos e profissionais de engenharia de software.',
    resources: [
      'Projetos',
      'Código e arquitetura',
      'Implementação de tarefas',
      'Code Review',
      'Harness',
      'Agentes de engenharia',
      'Project Brain',
      'GitHub e repositórios'
    ],
    quickStarts: ['implement', 'bug', 'analyze', 'tasks'],
    connections: ['service:github', 'service:jira', 'model', 'cloud']
  },
  {
    id: 'quality',
    label: 'Qualidade',
    icon: 'quality',
    summary: 'Testes, validação automatizada e as evidências de cada entrega.',
    audience: 'Para profissionais de QA, testes e validação de software.',
    resources: [
      'Avaliações do sistema',
      'Testes E2E',
      'Playwright',
      'Planos de testes',
      'Evidências',
      'Revisão de código',
      'Indicadores de qualidade',
      'Relatórios de execução'
    ],
    quickStarts: ['bug', 'tasks', 'analyze', 'implement'],
    connections: ['service:github', 'service:jira', 'model']
  },
  {
    id: 'management',
    label: 'Gestão',
    icon: 'management',
    summary: 'Backlog, indicadores e andamento dos projetos para decidir com clareza.',
    audience: 'Para gestores, Product Owners, Product Managers e responsáveis por operações e projetos.',
    resources: [
      'Portfólio',
      'Backlog',
      'Jira',
      'Roadmaps',
      'Indicadores',
      'Projetos',
      'Riscos',
      'Relatórios',
      'Gestão de atividades'
    ],
    quickStarts: ['tasks', 'analyze', 'bug', 'implement'],
    connections: ['service:jira', 'service:github', 'model']
  }
];

export function isUsageProfileId(value: unknown): value is UsageProfileId {
  return typeof value === 'string' && (USAGE_PROFILE_IDS as readonly string[]).includes(value);
}

/** Sem repetidos e na ordem canônica; o que não é perfil conhecido fica de fora. */
export function normalizeProfiles(values: readonly unknown[]): UsageProfileId[] {
  return USAGE_PROFILE_IDS.filter((id) => values.includes(id));
}

export function profilesOf(ids: readonly UsageProfileId[]): UsageProfile[] {
  return USAGE_PROFILES.filter((profile) => ids.includes(profile.id));
}

/**
 * A ordem combinada dos perfis: cada item fica na melhor posição que algum perfil escolhido lhe dá; o resto segue na ordem
 * original. Sem perfil, nada muda.
 */
export function orderByProfiles<T extends { id: string }>(items: readonly T[], ids: readonly UsageProfileId[]): T[] {
  const chosen = profilesOf(ids).filter((profile) => profile.quickStarts.length > 0);
  if (chosen.length === 0) return [...items];
  // Empate de posição: vale a ordem canônica dos perfis (Engenharia antes de Qualidade antes de Gestão).
  const rank = (item: T) => {
    const positions = chosen
      .map((profile, order) => ({ at: profile.quickStarts.indexOf(item.id), order }))
      .filter(({ at }) => at !== -1)
      .map(({ at, order }) => at * chosen.length + order);
    return positions.length > 0 ? Math.min(...positions) : Number.MAX_SAFE_INTEGER;
  };
  return items
    .map((item, index) => ({ item, index, rank: rank(item) }))
    .sort((a, b) => a.rank - b.rank || a.index - b.index)
    .map(({ item }) => item);
}

/** Se a conexão é das que algum perfil escolhido põe primeiro: o tipo inteiro ou o provedor daquele tipo. */
export function relevantConnection(ids: readonly UsageProfileId[], kind: ConnectionKind, provider: string): boolean {
  return profilesOf(ids).some(
    (profile) => profile.connections.includes(kind) || profile.connections.includes(`${kind}:${provider}`)
  );
}

function joinLabels(labels: readonly string[]): string {
  if (labels.length <= 1) return labels[0] ?? '';
  return `${labels.slice(0, -1).join(', ')} e ${labels[labels.length - 1]}`;
}

/** "Engenharia", "Engenharia e Qualidade", "Engenharia, Qualidade e Gestão". */
export function describeProfiles(ids: readonly UsageProfileId[]): string {
  return joinLabels(profilesOf(ids).map((profile) => profile.label));
}

const CONNECTION_LABELS: Record<string, string> = {
  'service:github': 'GitHub',
  'service:jira': 'Jira',
  model: 'um modelo de IA',
  cloud: 'a nuvem'
};

/** "GitHub, Jira e um modelo de IA": as conexões que o perfil põe primeiro, na ordem dele. */
export function describeConnections(profile: UsageProfile): string {
  return joinLabels(profile.connections.map((id) => CONNECTION_LABELS[id] ?? id));
}
