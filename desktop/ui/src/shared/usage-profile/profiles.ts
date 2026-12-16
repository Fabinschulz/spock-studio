/**
 * O perfil de uso orienta a experiência: a ordem dos atalhos da Home e quais conexões aparecem primeiro. Não é autorização:
 * nada que o Spock permite ou recusa olha para ele, e por isso ele mora só na tela, fora do motor.
 */
export type UsageProfileId = 'engineering' | 'quality' | 'management' | 'architecture' | 'infrastructure' | 'other';

/** Os tipos de conexão do hub: serviço (Jira, GitHub), nuvem e modelo de IA. */
export type ConnectionKind = 'service' | 'cloud' | 'model';

export interface UsageProfile {
  id: UsageProfileId;
  label: string;
  description: string;
  /** A ordem dos atalhos sob o campo da Home (ids de QUICK_STARTS). Os que não estão aqui vêm depois, na ordem de sempre. */
  quickStarts: readonly string[];
  /** As conexões que vêm primeiro no onboarding: tipo inteiro (`cloud`) ou um provedor (`service:jira`). */
  connections: readonly string[];
}

export const USAGE_PROFILES: readonly UsageProfile[] = [
  {
    id: 'engineering',
    label: 'Engenharia de software',
    description: 'Implementar, corrigir e revisar código.',
    quickStarts: ['implement', 'bug', 'tasks', 'analyze'],
    connections: ['service:github', 'service:jira', 'model']
  },
  {
    id: 'quality',
    label: 'Qualidade e testes',
    description: 'Revisar entregas, investigar defeitos e avaliar o sistema.',
    quickStarts: ['bug', 'tasks', 'analyze', 'implement'],
    connections: ['service:github', 'service:jira', 'model']
  },
  {
    id: 'management',
    label: 'Gestão e produto',
    description: 'Acompanhar tarefas, prazos e riscos.',
    quickStarts: ['tasks', 'analyze', 'bug', 'implement'],
    connections: ['service:jira', 'service:github', 'model']
  },
  {
    id: 'architecture',
    label: 'Arquitetura de software',
    description: 'Entender a estrutura, as decisões e a modernização do projeto.',
    quickStarts: ['analyze', 'implement', 'tasks', 'bug'],
    connections: ['service:github', 'model', 'cloud']
  },
  {
    id: 'infrastructure',
    label: 'Infraestrutura e Cloud',
    description: 'Ler a nuvem, a infraestrutura como código e as operações.',
    quickStarts: ['analyze', 'bug', 'implement', 'tasks'],
    connections: ['cloud', 'service:github', 'model']
  },
  {
    id: 'other',
    label: 'Outro perfil',
    description: 'Sem ordem preferida: tudo aparece como de costume.',
    quickStarts: [],
    connections: []
  }
];

export function usageProfile(id: UsageProfileId | null): UsageProfile | null {
  return USAGE_PROFILES.find((profile) => profile.id === id) ?? null;
}

/** A ordem do perfil primeiro; o resto segue na ordem original. Sem perfil, nada muda. */
export function orderByProfile<T extends { id: string }>(items: readonly T[], profile: UsageProfile | null): T[] {
  if (!profile || profile.quickStarts.length === 0) return [...items];
  const rank = (item: T) => {
    const at = profile.quickStarts.indexOf(item.id);
    return at === -1 ? profile.quickStarts.length + items.indexOf(item) : at;
  };
  return [...items].sort((a, b) => rank(a) - rank(b));
}

/** Se a conexão é das que o perfil põe primeiro: o tipo inteiro ou o provedor daquele tipo. */
export function relevantConnection(profile: UsageProfile | null, kind: ConnectionKind, provider: string): boolean {
  if (!profile) return false;
  return profile.connections.includes(kind) || profile.connections.includes(`${kind}:${provider}`);
}
