import type { AskKind } from '@/features/ask';
import { paths } from '@/shared/routing';

import type { JourneyId } from '../journey-grid/journeys';

export type CapabilityTone = 'database' | 'integrations' | 'routines' | 'analyze' | 'request' | 'code';

export type CapabilityAction =
  | { type: 'navigate'; to: string; needsProject?: boolean }
  | { type: 'starter'; kind: AskKind }
  | { type: 'journey'; id: JourneyId }
  | { type: 'pickProject' };

export interface SpockCapability {
  id: string;
  title: string;
  description: string;
  tone: CapabilityTone;
  action: CapabilityAction;
  primary?: boolean;
  /** Só aparece quando ainda não há projeto aberto. */
  onlyWithoutProject?: boolean;
  /** Some quando não há projeto aberto. */
  requiresProject?: boolean;
}

export interface CapabilityContext {
  hasProject: boolean;
  hasRecents: boolean;
}

const OPEN_PROJECT: SpockCapability = {
  id: 'open-project',
  title: 'Conectar meu primeiro projeto',
  description: 'Escolha a pasta para o Spock ler a estrutura e preparar o ambiente neste computador.',
  tone: 'analyze',
  action: { type: 'pickProject' },
  primary: true,
  onlyWithoutProject: true
};

const OPEN_RECENT: SpockCapability = {
  ...OPEN_PROJECT,
  title: 'Abrir um projeto',
  description: 'Retome um projeto recente ou escolha outra pasta para trabalhar.'
};

const WITH_PROJECT: readonly SpockCapability[] = [
  {
    id: 'database',
    title: 'Consultar bancos',
    description: 'Explore o esquema e rode consultas de leitura no estúdio de banco do projeto.',
    tone: 'database',
    action: { type: 'navigate', to: paths.projectDatabase, needsProject: true },
    primary: true,
    requiresProject: true
  },
  {
    id: 'integrations',
    title: 'Agir nos seus serviços',
    description: 'GitHub, Jira e outras ferramentas que você conectou neste computador.',
    tone: 'integrations',
    action: { type: 'navigate', to: paths.integrations }
  },
  {
    id: 'routines',
    title: 'Automatizar rotinas',
    description: 'Tarefas recorrentes com aprovação sua antes de rodar de verdade.',
    tone: 'routines',
    action: { type: 'navigate', to: paths.routines }
  },
  {
    id: 'analyze',
    title: 'Analisar o projeto',
    description: 'Veja o que o Spock já entendeu: tecnologias, padrões e o que foi executado.',
    tone: 'analyze',
    action: { type: 'journey', id: 'project-overview' },
    requiresProject: true
  },
  {
    id: 'request',
    title: 'Pedir uma mudança',
    description: 'Mostra o impacto no projeto antes de mexer em qualquer arquivo.',
    tone: 'request',
    action: { type: 'starter', kind: 'request' },
    requiresProject: true
  },
  {
    id: 'code',
    title: 'Entender o código',
    description: 'Faça perguntas sobre o repositório sem alterar nada.',
    tone: 'code',
    action: { type: 'starter', kind: 'agent' },
    requiresProject: true
  }
];

const WITHOUT_PROJECT: readonly SpockCapability[] = [
  OPEN_PROJECT,
  {
    id: 'portfolio',
    title: 'Consultar meus projetos',
    description: 'Prazos, riscos e entregas de todos os projetos, sem abrir código.',
    tone: 'integrations',
    action: { type: 'navigate', to: paths.portfolio }
  },
  {
    id: 'integrations',
    title: 'Conectar ferramentas',
    description: 'Ligue GitHub, Jira e outras contas com credencial só neste computador.',
    tone: 'integrations',
    action: { type: 'navigate', to: paths.integrations }
  },
  {
    id: 'models',
    title: 'Preparar modelos de IA',
    description: 'Escolha provedores e limites para os pedidos que passam pelo Spock.',
    tone: 'request',
    action: { type: 'navigate', to: paths.connectionsModels }
  },
  {
    id: 'runs',
    title: 'Central de execuções',
    description: 'Acompanhe o que já rodou, o que falhou e o que aguarda aprovação.',
    tone: 'routines',
    action: { type: 'navigate', to: paths.runs }
  },
  {
    id: 'routines',
    title: 'Ver rotinas',
    description: 'Automações que você pode ligar quando o primeiro projeto estiver aberto.',
    tone: 'code',
    action: { type: 'navigate', to: paths.routines }
  }
];

export function capabilitiesFor({ hasProject, hasRecents }: CapabilityContext): readonly SpockCapability[] {
  if (!hasProject) {
    const open = hasRecents ? OPEN_RECENT : OPEN_PROJECT;
    return [open, ...WITHOUT_PROJECT.slice(1)];
  }
  return WITH_PROJECT;
}
