import { awaitingRunsLabel } from '@/features/review-center';
import { executionPattern, isWithin, pathTo, paths } from '@/shared/routing';
import {
  AppsIcon,
  AssignmentIcon,
  BookOpenIcon,
  BriefcaseIcon,
  BroadCastIcon,
  CalendarIcon,
  ChartBarIcon,
  ChartPieIcon,
  ChatIcon,
  CheckCircleIcon,
  CheckRectangleIcon,
  GlobeIcon,
  GridIcon,
  Home01Icon,
  InfoIcon,
  IntersectingArrowsIcon,
  LibraryIcon,
  MonitorIcon,
  PlayIcon,
  ReportIcon,
  SettingIcon,
  ShieldAlertIcon,
  ShieldCheckIcon,
  UserNetworkIcon
} from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

/** Uma tela que divide o item do menu com outras. `keywords` guarda o nome antigo, para a busca ainda achá-la por ele. */
export interface NavTab {
  id: string;
  label: string;
  to: string;
  keywords?: string;
}

export interface NavItem {
  id: string;
  /** O nome que a pessoa lê: diz para que a tela serve. */
  label: string;
  icon: ReactNode;
  /** Uma frase sobre o que se faz ali; a busca a mostra e a usa para achar a tela. */
  description?: string;
  /** A versão curta da descrição, que cabe sob o nome no painel da área: diz para que a tela serve a quem não conhece o nome. */
  summary?: string;
  /** O nome técnico, quando difere do apresentado: quem o conhece ainda acha a tela por ele. */
  technical?: string;
  /** Outras palavras com que a pessoa procura a tela, que o nome e a descrição não trazem (como "documentos"). */
  keywords?: string;
  /** A tela só tem o que mostrar com um projeto aberto: sem ele, o painel a guarda em "Depois de abrir um projeto". */
  needsProject?: boolean;
  /** Sem destino = indisponível; `unavailableReason` diz por quê. */
  to?: string;
  end?: boolean;
  unavailableReason?: string;
  activity?: { label: string; text: string; tone: 'warning' | 'info' };
  /** O item fica marcado em qualquer uma delas, e a página mostra as abas para ir de uma à outra. */
  tabs?: readonly NavTab[];
}

/**
 * Destinos da barra principal. Cinco áreas de trabalho + Configurações no pé.
 * `work` / `review` / `more` substituem a divisão antiga por Engenharia · Gestão · Histórico,
 * para a barra mostrar intenção (trabalhar, conectar, revisar) e o restante sob Mais.
 */
export type AreaId = 'home' | 'work' | 'connections' | 'review' | 'more' | 'settings';

/** Uma área do aplicativo: um destino na barra e, ao lado, as telas dela. O Início não tem telas próprias. */
export interface NavArea {
  id: AreaId;
  label: string;
  icon: ReactNode;
  to: string;
  description: string;
  items: NavItem[];
  /** Telas da área que não aparecem na lista (abrem a partir de outra). */
  alsoOwns?: readonly string[];
  /** Quando há telas que só funcionam com um projeto aberto: o aviso que o painel mostra enquanto não há. */
  needsProjectNotice?: string;
}

const EXECUTION_PREFIX = executionPattern.split('/:')[0] ?? '';

const HOME: NavArea = {
  id: 'home',
  label: 'Início',
  icon: <Home01Icon fontSize="small" />,
  to: pathTo('home'),
  description: 'Comece uma atividade ou continue de onde parou.',
  items: []
};

const WORK: NavArea = {
  id: 'work',
  label: 'Trabalho',
  icon: <MonitorIcon fontSize="small" />,
  to: pathTo('project'),
  description: 'O projeto aberto: regras e assistentes, pedidos, conhecimento, segurança e infraestrutura.',
  alsoOwns: [paths.idea],
  needsProjectNotice: 'Abra um projeto para liberar as outras telas.',
  items: [
    {
      id: 'project',
      label: 'Resumo do projeto',
      needsProject: true,
      summary: 'Resumo do que há no projeto aberto',
      keywords: 'visão geral engenharia',
      icon: <BriefcaseIcon fontSize="small" />,
      description: 'O que o Spock Studio encontrou no projeto aberto.',
      to: pathTo('project'),
      end: true
    },
    {
      id: 'harness',
      label: 'Regras e assistentes',
      needsProject: true,
      summary: 'Prepare e confira as regras da IA',
      technical: 'Harness',
      keywords: 'padrões do projeto engenharia',
      icon: <ShieldCheckIcon fontSize="small" />,
      description: 'Prepare, confira e amplie as regras, verificações e assistentes de IA do projeto.',
      to: pathTo('projectHarness'),
      tabs: [
        { id: 'harness-state', label: 'Estado e revisões', to: pathTo('projectHarness') },
        {
          id: 'configure',
          label: 'Configurar',
          to: pathTo('configure'),
          keywords: 'preparar ler a pasta do projeto regras assistentes de IA'
        },
        {
          id: 'catalog',
          label: 'Biblioteca de capacidades',
          to: pathTo('projectCatalog'),
          keywords: 'catálogo skills hooks agentes MCP assistentes capacidades'
        },
        {
          id: 'database',
          label: 'Banco de dados',
          to: pathTo('projectDatabase'),
          keywords: 'banco credenciais senha cofre consulta SQL postgres mysql dbhub MCP somente leitura'
        }
      ]
    },
    {
      id: 'requests',
      label: 'Pedidos',
      summary: 'Peça uma mudança e veja o impacto',
      icon: <AssignmentIcon fontSize="small" />,
      description: 'Descreva o que quer mudar e veja o impacto antes de mexer em qualquer arquivo.',
      keywords: 'pedido de engenharia workflow',
      to: pathTo('engineeringRequest')
    },
    {
      id: 'knowledge',
      label: 'Conhecimento',
      needsProject: true,
      summary: 'O que a IA pode ler do projeto',
      technical: 'RAG',
      keywords: 'documentos arquivos indexados busca',
      icon: <BookOpenIcon fontSize="small" />,
      description: 'O que os assistentes podem ler do projeto e o que fica de fora.',
      to: pathTo('projectKnowledge')
    },
    {
      id: 'security',
      label: 'Segurança',
      needsProject: true,
      summary: 'Procura segredos e riscos',
      icon: <ShieldAlertIcon fontSize="small" />,
      description: 'Procura segredos e riscos no projeto e propõe a correção.',
      to: pathTo('security')
    },
    {
      id: 'quality',
      label: 'Revisão de código',
      needsProject: true,
      summary: 'Revisa o que mudou no código',
      keywords: 'code review alterações diff commit branch qualidade juízes',
      icon: <CheckCircleIcon fontSize="small" />,
      description: 'Revisa o que mudou no git, só leitura, com evidências e o que não pôde ser verificado.',
      to: pathTo('quality')
    },
    // A infraestrutura é do projeto (os .tf dele, a nuvem dele), não do computador: fica com o Trabalho.
    {
      id: 'infrastructure',
      label: 'Infraestrutura',
      summary: 'Arquivos de infraestrutura do projeto',
      technical: 'IaC OpenTofu Terraform',
      icon: <GlobeIcon fontSize="small" />,
      description: 'Os arquivos de infraestrutura do projeto: validar, planejar e aplicar.',
      to: pathTo('infrastructure')
    }
  ]
};

/** O que espera a pessoa: aprovações primeiro; o histórico completo de execuções ao lado. */
const REVIEW: NavArea = {
  id: 'review',
  label: 'Revisar',
  icon: <CheckRectangleIcon fontSize="small" />,
  to: pathTo('review'),
  description: 'O que espera a sua decisão e o que o Spock Studio executou.',
  alsoOwns: [EXECUTION_PREFIX],
  items: [
    {
      id: 'review',
      label: 'Para revisar',
      keywords: 'aprovar aprovação pendências decisões esperando fila histórico atividade',
      summary: 'O que espera a sua decisão',
      icon: <CheckRectangleIcon fontSize="small" />,
      description: 'Execuções, passos do plano de modernização e planos de infraestrutura que esperam a sua decisão.',
      to: pathTo('review')
    },
    {
      id: 'runs',
      label: 'Execuções',
      summary: 'O que rodou e o que espera você',
      keywords: 'histórico atividade',
      icon: <PlayIcon fontSize="small" />,
      description: 'Tudo o que foi executado, o que está andando e o que espera a sua aprovação.',
      to: pathTo('runs')
    },
    {
      id: 'routines',
      label: 'Rotinas',
      summary: 'Sequências reutilizáveis de leituras',
      keywords: 'automação automatizar passos modelos tarefas',
      icon: <AssignmentIcon fontSize="small" />,
      description: 'Monte, salve e execute sequências de leituras do projeto sob demanda.',
      to: pathTo('routines')
    }
  ]
};

const CONNECTIONS: NavArea = {
  id: 'connections',
  label: 'Conexões',
  icon: <IntersectingArrowsIcon fontSize="small" />,
  to: pathTo('connections'),
  description: 'As ferramentas, a nuvem e os modelos de IA que o Spock Studio pode usar.',
  items: [
    {
      id: 'connections-hub',
      label: 'Visão geral',
      keywords: 'conexões saúde estado conferir funcionando',
      summary: 'O que está conectado e como está',
      icon: <IntersectingArrowsIcon fontSize="small" />,
      description: 'Todas as conexões em um lugar, com o estado de cada uma e como corrigir o que falhou.',
      to: pathTo('connections'),
      end: true
    },
    {
      id: 'integrations',
      label: 'Serviços',
      keywords: 'github jira ferramentas',
      summary: 'Ferramentas, como GitHub e Jira',
      icon: <AppsIcon fontSize="small" />,
      description: 'Conecte as ferramentas da equipe, como GitHub e Jira, e decida o que cada projeto pode ler.',
      technical: 'Integrações GitHub Jira',
      to: pathTo('integrations')
    },
    {
      id: 'cloud',
      label: 'Nuvem',
      summary: 'Contas de nuvem para consulta',
      icon: <BroadCastIcon fontSize="small" />,
      description: 'Contas de nuvem que o projeto pode consultar.',
      technical: 'Conexões cloud AWS Azure Google',
      to: pathTo('cloud')
    },
    {
      id: 'models',
      label: 'Modelos de IA',
      summary: 'A IA que responde aos pedidos',
      icon: <LibraryIcon fontSize="small" />,
      description: 'O provedor e o modelo de IA que respondem aos pedidos.',
      technical: 'Minha IA provedores chave de API',
      keywords: 'configurações preferências',
      to: pathTo('connectionsModels')
    },
    {
      id: 'agents',
      label: 'Agentes de IA',
      summary: 'Ferramentas de IA deste computador',
      icon: <UserNetworkIcon fontSize="small" />,
      description: 'Peça a uma ferramenta de IA instalada neste computador ou ligue o Spock na sua IDE.',
      keywords: 'assistentes especializados MCP IDE',
      to: pathTo('agents'),
      tabs: [
        {
          id: 'agents-ask',
          label: 'Pedir',
          to: pathTo('agents'),
          keywords: 'agente local perguntar ferramenta CLI'
        },
        {
          id: 'agents-ide',
          label: 'Usar na IDE',
          to: pathTo('agentsIde'),
          keywords: 'MCP Cursor Claude Codex Gemini configurar diagnóstico'
        }
      ]
    }
  ]
};

/**
 * Gestão, linha do tempo e uso de modelos: úteis, mas não competem com Trabalho / Revisar / Conexões
 * na barra de primeiro nível.
 */
const MORE: NavArea = {
  id: 'more',
  label: 'Mais',
  icon: <ChartPieIcon fontSize="small" />,
  to: pathTo('portfolio'),
  description: 'Gestão do portfólio, linha do tempo e uso de modelos.',
  needsProjectNotice: 'Abra um projeto para liberar Andamento, Relatório e o histórico do projeto.',
  items: [
    {
      id: 'portfolio',
      label: 'Portfólio',
      summary: 'Todos os projetos, lado a lado',
      keywords: 'gestão',
      icon: <GridIcon fontSize="small" />,
      description: 'Prazos, riscos e entregas de todos os projetos, lado a lado.',
      to: pathTo('portfolio')
    },
    {
      id: 'management',
      label: 'Andamento',
      needsProject: true,
      keywords: 'acompanhamento gestão',
      summary: 'Andamento do projeto aberto',
      icon: <ChartBarIcon fontSize="small" />,
      description: 'O andamento do projeto aberto: atividades, riscos, marcos e decisões.',
      to: pathTo('management'),
      end: true
    },
    {
      id: 'assistant',
      label: 'Assistente',
      summary: 'Pergunte sobre prazos e riscos',
      keywords: 'gestão',
      icon: <ChatIcon fontSize="small" />,
      description: 'Pergunte sobre andamento, riscos e previsão, de um projeto ou de vários.',
      to: pathTo('assistant')
    },
    {
      id: 'report',
      label: 'Relatório',
      needsProject: true,
      summary: 'Resumo pronto para compartilhar',
      keywords: 'gestão',
      icon: <ReportIcon fontSize="small" />,
      description: 'O resumo do projeto pronto para compartilhar.',
      to: pathTo('report')
    },
    {
      id: 'usage',
      label: 'Uso de modelos',
      keywords: 'tokens custo gasto consumo modelo projeto histórico',
      summary: 'Tokens por projeto e por modelo',
      icon: <ChartBarIcon fontSize="small" />,
      description: 'Quanto de modelo de IA cada projeto e cada modelo consumiu, em tokens, num período.',
      to: pathTo('usage')
    },
    {
      id: 'history',
      label: 'Histórico do projeto',
      keywords: 'atividade linha do tempo auditoria',
      summary: 'A linha do tempo e a auditoria',
      needsProject: true,
      icon: <CalendarIcon fontSize="small" />,
      description: 'A linha do tempo do projeto e a trilha de auditoria.',
      to: pathTo('timeline'),
      tabs: [
        { id: 'timeline', label: 'Linha do tempo', to: pathTo('timeline') },
        { id: 'audit', label: 'Auditoria', to: pathTo('audit') }
      ]
    }
  ]
};

/** Preferências do aplicativo. Modelos de IA ficam só em Conexões: uma entrada, um lugar. */
const SETTINGS: NavArea = {
  id: 'settings',
  label: 'Configurações',
  icon: <SettingIcon fontSize="small" />,
  to: pathTo('settingsDiagnostics'),
  description: 'Preferências do aplicativo neste computador.',
  alsoOwns: [paths.settings, paths.settingsAi],
  items: [
    {
      id: 'settings-diagnostics',
      label: 'Diagnóstico',
      summary: 'O estado do app e o registro',
      icon: <InfoIcon fontSize="small" />,
      description: 'O estado do motor e o registro para suporte.',
      to: pathTo('settingsDiagnostics')
    },
    {
      id: 'settings-notifications',
      label: 'Notificações',
      summary: 'Avisos do sistema operacional',
      icon: <InfoIcon fontSize="small" />,
      description: 'Aprovação pendente, falha de rotina e sincronização.',
      to: pathTo('settingsNotifications')
    },
    {
      id: 'settings-language',
      label: 'Idioma',
      summary: 'Interface e agentes',
      icon: <InfoIcon fontSize="small" />,
      description: 'Idioma da interface e preferência separada para respostas dos agentes.',
      to: pathTo('settingsLanguage')
    },
    {
      id: 'settings-updates',
      label: 'Atualizações',
      summary: 'Versão e canal de release',
      icon: <InfoIcon fontSize="small" />,
      description: 'Versão instalada e checagem manual de novas releases.',
      to: pathTo('settingsUpdates')
    },
    {
      id: 'settings-about',
      label: 'Sobre',
      summary: 'Versão e licenças',
      icon: <BookOpenIcon fontSize="small" />,
      description: 'Versão, licenças e o que o nome quer dizer.',
      to: pathTo('settingsAbout')
    }
  ]
};

/** Na ordem da barra. As Configurações ficam no pé dela: são preferência do aplicativo, não tela de trabalho. */
export const WORK_AREAS: readonly NavArea[] = [HOME, WORK, CONNECTIONS, REVIEW, MORE];
export const SETTINGS_AREA = SETTINGS;
export const AREAS: readonly NavArea[] = [...WORK_AREAS, SETTINGS];

const prefixesOfItem = (item: NavItem): string[] =>
  [item.to, ...(item.tabs ?? []).map((tab) => tab.to)].filter((prefix): prefix is string => Boolean(prefix));

function prefixesOf(area: NavArea): string[] {
  return [...area.items.flatMap(prefixesOfItem), ...(area.alsoOwns ?? [])];
}

/** O item é a tela aberta, ou uma das abas que ele divide. */
export const itemHolds = (item: NavItem, pathname: string): boolean =>
  prefixesOfItem(item).some((prefix) => isWithin(pathname, prefix));

/** A área que contém a tela aberta, pelo prefixo mais específico; `null` numa rota que nenhuma área conhece. */
export function areaOf(pathname: string): NavArea | null {
  if (pathname === HOME.to) return HOME;
  let best: { area: NavArea; length: number } | null = null;
  for (const area of AREAS) {
    for (const prefix of prefixesOf(area)) {
      if (isWithin(pathname, prefix) && (best === null || prefix.length > best.length))
        best = { area, length: prefix.length };
    }
  }
  return best?.area ?? null;
}

/**
 * Sem projeto aberto, Andamento e Relatório não têm o que mostrar: o Portfólio cobre todos os projetos.
 * A área Mais já abre no Portfólio; este helper mantém o destino estável se a área voltar a apontar para Andamento.
 */
export function areaDestination(area: NavArea, hasProject: boolean): string {
  if (area.id === 'more' && !hasProject) return paths.portfolio;
  return area.to;
}

/** A aba da tela aberta, com a área e o item que a contêm; `null` quando a tela não divide item com outras. */
export function tabOwner(pathname: string): { area: NavArea; item: NavItem; tab: NavTab } | null {
  for (const area of AREAS) {
    for (const item of area.items) {
      const tab = item.tabs?.find((entry) => entry.to === pathname);
      if (tab) return { area, item, tab };
    }
  }
  return null;
}

export interface RunActivityCount {
  running: number;
  awaitingApproval: number;
}

/**
 * O que espera a pessoa vem antes do que só está andando: com aprovação pendente o aviso mostra esse número, em tom de
 * atenção; senão, o de execuções em andamento. O nome acessível do link diz os dois.
 */
export function describeRunActivity(activity: RunActivityCount | null): NavItem['activity'] {
  if (!activity) return undefined;
  const { running, awaitingApproval } = activity;
  if (running === 0 && awaitingApproval === 0) return undefined;

  const label = [
    awaitingApproval > 0 ? `${awaitingApproval} aguardando aprovação` : null,
    running > 0 ? `${running} em andamento` : null
  ]
    .filter(Boolean)
    .join(', ');
  return awaitingApproval > 0
    ? { text: String(awaitingApproval), label, tone: 'warning' }
    : { text: String(running), label, tone: 'info' };
}

/** O mesmo número da leitura global de execuções esperando aprovação: os planos por projeto só se leem na própria tela. */
export function describeReviewCount(count: number): NavItem['activity'] {
  return count > 0 ? { text: String(count), label: awaitingRunsLabel(count), tone: 'warning' } : undefined;
}
