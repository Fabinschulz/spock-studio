import { attentionLabel } from '@/features/connections-hub';
import { awaitingRunsLabel } from '@/features/review-center';
import { executionPattern, isWithin, pathTo, paths } from '@/shared/routing';
import { AppIcon } from '@/shared/components';
import { USAGE_PROFILE_IDS, type UsageProfileId } from '@/shared/usage-profile';
import type { ReactNode } from 'react';

/** Uma tela que divide o item do menu com outras. `keywords` guarda o nome antigo, para a busca ainda achá-la por ele. */
export interface NavTab {
  id: string;
  label: string;
  to: string;
  keywords?: string;
  /** Vale no lugar do layout do item: uma jornada passo a passo pode dividir o item com uma área de trabalho. */
  layout?: 'page' | 'workspace';
}

/** Tinta leve do ícone: sotaque semântico, sem neon. */
export type NavIconTone = 'primary' | 'success' | 'warning' | 'danger' | 'info' | 'neutral';

export interface NavItem {
  id: string;
  /** O painel abre uma seção com este título quando o grupo muda de um item para o seguinte. */
  group?: string;
  /** O nome que a pessoa lê: diz para que a tela serve. */
  label: string;
  icon: ReactNode;
  /** Cor do ícone no menu; o padrão herda o sotaque da área. */
  iconTone?: NavIconTone;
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
  /**
   * `workspace` entrega à tela a área de trabalho inteira, sem margem nem rolagem da página: a tela organiza as próprias
   * regiões (lista, editor, resultado). O padrão é a página, com a coluna de leitura.
   */
  layout?: 'page' | 'workspace';
  /** Os perfis que veem a tela no menu; sem a lista, todos. Visibilidade, não autorização: a rota abre do mesmo jeito. */
  profiles?: readonly UsageProfileId[];
}

/**
 * Destinos da sidebar, por responsabilidade: o que se faz agora (`home`), a IA que amplifica o trabalho
 * (`intelligence`), o projeto, do código à gestão (`projects`), a verificação e a decisão humana (`quality`), o que o
 * aplicativo alcança fora dele (`connections`) e as preferências do aplicativo (`settings`).
 */
export type AreaId = 'home' | 'intelligence' | 'projects' | 'quality' | 'connections' | 'settings';

/** Uma área do aplicativo: um grupo da sidebar e, dentro dele, as telas. A Home não tem telas próprias. */
export interface NavArea {
  id: AreaId;
  label: string;
  icon: ReactNode;
  to: string;
  description: string;
  /** Nomes antigos da área, para a busca ainda achá-la por eles. */
  keywords?: string;
  items: NavItem[];
  /** Telas da área que não aparecem na lista (abrem a partir de outra). */
  alsoOwns?: readonly string[];
  /** Quando há telas que só funcionam com um projeto aberto: o aviso que o painel mostra enquanto não há. */
  needsProjectNotice?: string;
  /** As telas da área são do projeto aberto: o painel diz de qual projeto, para não se confundir com o que é global. */
  projectScoped?: boolean;
  /** Os perfis que veem a área no menu; sem a lista, todos. Dentro dela, cada tela ainda pode restringir. */
  profiles?: readonly UsageProfileId[];
}

const EXECUTION_PREFIX = executionPattern.split('/:')[0] ?? '';

const HOME: NavArea = {
  id: 'home',
  label: 'Home',
  icon: <AppIcon name="home" />,
  to: pathTo('home'),
  description: 'O que fazer agora e o estado da inteligência.',
  keywords: 'início home começar',
  items: []
};

/** Modelos, agentes, regras, rotinas e consumo: a IA que amplifica o que a pessoa já usa. */
const INTELLIGENCE: NavArea = {
  id: 'intelligence',
  label: 'Inteligência',
  icon: <AppIcon name="intelligence" />,
  to: pathTo('connectionsModels'),
  description: 'Modelos, agentes, regras e rotinas de IA, e quanto de modelo cada projeto consumiu.',
  keywords: 'preparar ia',
  needsProjectNotice: 'Abra um projeto para preparar as regras da IA.',
  items: [
    {
      id: 'models',
      group: 'Modelos e agentes',
      label: 'Modelos de IA',
      summary: 'A IA que responde aos pedidos',
      icon: <AppIcon name="model" />,
      iconTone: 'info',
      description: 'O provedor e o modelo de IA que respondem aos pedidos.',
      technical: 'Minha IA provedores chave de API',
      keywords: 'configurações preferências conexões',
      to: pathTo('connectionsModels')
    },
    {
      id: 'agents',
      profiles: ['engineering'],
      group: 'Modelos e agentes',
      label: 'Agentes de IA',
      summary: 'Ferramentas de IA deste computador',
      icon: <AppIcon name="agent" />,
      iconTone: 'primary',
      description: 'Peça a uma ferramenta de IA instalada neste computador ou ligue o Spock na sua IDE.',
      keywords: 'assistentes especializados MCP IDE conexões',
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
    },
    {
      id: 'harness',
      profiles: ['engineering'],
      group: 'Preparar a IA',
      label: 'Regras e assistentes',
      needsProject: true,
      summary: 'Prepare e confira as regras da IA',
      technical: 'Harness',
      keywords: 'padrões do projeto engenharia conexões',
      icon: <AppIcon name="harness" />,
      iconTone: 'success',
      description: 'Prepare, confira e amplie as regras, verificações e assistentes de IA do projeto.',
      to: pathTo('projectHarness'),
      layout: 'workspace',
      tabs: [
        { id: 'harness-state', label: 'Estado e revisões', to: pathTo('projectHarness') },
        {
          id: 'configure',
          label: 'Configurar',
          to: pathTo('configure'),
          layout: 'page',
          keywords: 'preparar ler a pasta do projeto regras assistentes de IA'
        },
        {
          id: 'catalog',
          label: 'Biblioteca de capacidades',
          to: pathTo('projectCatalog'),
          keywords: 'catálogo skills hooks agentes MCP assistentes capacidades'
        }
      ]
    },
    {
      id: 'routines',
      profiles: ['engineering', 'quality'],
      group: 'Rotinas e consumo',
      label: 'Rotinas',
      summary: 'Sequências reutilizáveis de leituras',
      keywords: 'automação automatizar passos modelos tarefas trabalho operações',
      icon: <AppIcon name="routine" />,
      description: 'Monte, salve e execute sequências de leituras do projeto sob demanda.',
      to: pathTo('routines')
    },
    {
      id: 'usage',
      group: 'Rotinas e consumo',
      label: 'Uso de modelos',
      keywords: 'tokens custo gasto consumo modelo projeto histórico gestão',
      summary: 'Tokens por projeto e por modelo',
      icon: <AppIcon name="usage" />,
      description: 'Quanto de modelo de IA cada projeto e cada modelo consumiu, em tokens, num período.',
      to: pathTo('usage')
    }
  ]
};

/**
 * O projeto, do código à gestão: cada perfil vê as suas telas, por isso a área não restringe perfil. O pedido de
 * engenharia continua com tela própria, mas fora da lista: a Home já o prepara e inicia na conversa.
 */
const PROJECTS: NavArea = {
  id: 'projects',
  label: 'Projetos',
  icon: <AppIcon name="project" />,
  to: pathTo('project'),
  description: 'O código do projeto aberto, o ciclo até a entrega e os prazos e riscos de todos os projetos.',
  keywords: 'engenharia gestão operações projeto trabalho código',
  alsoOwns: [paths.idea, paths.engineeringRequest, EXECUTION_PREFIX],
  needsProjectNotice: 'Abra um projeto para liberar as telas que dependem dele.',
  projectScoped: true,
  items: [
    {
      id: 'project',
      profiles: ['engineering'],
      group: 'O código',
      label: 'Resumo do projeto',
      needsProject: true,
      summary: 'Resumo do que há no projeto aberto',
      keywords: 'visão geral engenharia',
      icon: <AppIcon name="overview" />,
      description: 'O que o Spock Studio encontrou no projeto aberto.',
      to: pathTo('project'),
      end: true
    },
    {
      id: 'architecture',
      profiles: ['engineering'],
      group: 'O código',
      label: 'Arquitetura',
      needsProject: true,
      summary: 'Avaliação e plano de modernização',
      keywords: 'camadas dependências divergências referências versões atualizar saltos de versão engenharia',
      icon: <AppIcon name="architecture" />,
      description: 'O que o código é hoje, a avaliação do seu agente contra as referências e o plano de modernização.',
      to: pathTo('projectArchitecture'),
      layout: 'workspace'
    },
    {
      id: 'knowledge',
      profiles: ['engineering'],
      group: 'O código',
      label: 'Conhecimento',
      needsProject: true,
      summary: 'O que a IA pode ler do projeto',
      technical: 'RAG',
      keywords: 'documentos arquivos indexados busca projeto inteligência',
      icon: <AppIcon name="knowledge" />,
      iconTone: 'info',
      description: 'O que os assistentes podem ler do projeto e o que fica de fora.',
      to: pathTo('projectKnowledge'),
      layout: 'workspace'
    },
    {
      id: 'cycle',
      profiles: ['engineering'],
      group: 'Entregar',
      label: 'Ciclo de engenharia',
      summary: 'Cada tarefa, da demanda à entrega',
      keywords: 'tarefa pipeline etapas demanda planejamento qualidade pull request qa entrega trace trabalho',
      icon: <AppIcon name="cycle" />,
      description:
        'Onde cada tarefa está no ciclo: demanda, planejamento, engenharia, qualidade, PR, QA e a sua decisão de entrega.',
      to: pathTo('cycle')
    },
    {
      id: 'runs',
      profiles: ['engineering', 'quality'],
      group: 'Entregar',
      label: 'Execuções',
      summary: 'O que rodou e o que espera você',
      keywords: 'histórico atividade trabalho operações',
      icon: <AppIcon name="run" />,
      iconTone: 'info',
      description: 'Tudo o que foi executado, o que está andando e o que espera a sua aprovação.',
      to: pathTo('runs')
    },
    // A infraestrutura é do projeto (os .tf dele, a nuvem dele), não do computador: fica em Projetos.
    {
      id: 'infrastructure',
      profiles: ['engineering'],
      group: 'Operar e acompanhar',
      label: 'Infraestrutura',
      summary: 'Arquivos de infraestrutura do projeto',
      technical: 'IaC OpenTofu Terraform',
      keywords: 'engenharia',
      icon: <AppIcon name="infrastructure" />,
      description: 'Os arquivos de infraestrutura do projeto: validar, planejar e aplicar.',
      to: pathTo('infrastructure')
    },
    {
      id: 'history',
      profiles: ['engineering'],
      group: 'Operar e acompanhar',
      label: 'Histórico do projeto',
      keywords: 'atividade linha do tempo auditoria projeto engenharia',
      summary: 'A linha do tempo e a auditoria',
      needsProject: true,
      icon: <AppIcon name="timeline" />,
      description: 'A linha do tempo do projeto e a trilha de auditoria.',
      to: pathTo('timeline'),
      tabs: [
        { id: 'timeline', label: 'Linha do tempo', to: pathTo('timeline') },
        { id: 'audit', label: 'Auditoria', to: pathTo('audit') }
      ]
    },
    {
      id: 'portfolio',
      profiles: ['management'],
      group: 'Gestão',
      label: 'Portfólio',
      summary: 'Todos os projetos, lado a lado',
      keywords: 'gestão',
      icon: <AppIcon name="portfolio" />,
      description: 'Prazos, riscos e entregas de todos os projetos, lado a lado.',
      to: pathTo('portfolio')
    },
    {
      id: 'management',
      profiles: ['management'],
      group: 'Gestão',
      label: 'Andamento',
      needsProject: true,
      keywords: 'acompanhamento gestão',
      summary: 'Andamento do projeto aberto',
      icon: <AppIcon name="progress" />,
      description: 'O andamento do projeto aberto: atividades, riscos, marcos e decisões.',
      to: pathTo('management'),
      end: true,
      layout: 'workspace'
    },
    {
      id: 'assistant',
      profiles: ['management'],
      group: 'Gestão',
      label: 'Assistente',
      summary: 'Pergunte sobre prazos e riscos',
      keywords: 'gestão',
      icon: <AppIcon name="assistant" />,
      description: 'Pergunte sobre andamento, riscos e previsão, de um projeto ou de vários.',
      to: pathTo('assistant')
    },
    {
      id: 'report',
      profiles: ['management'],
      group: 'Gestão',
      label: 'Relatório',
      needsProject: true,
      summary: 'Resumo pronto para compartilhar',
      keywords: 'gestão',
      icon: <AppIcon name="report" />,
      description: 'O resumo do projeto pronto para compartilhar.',
      to: pathTo('report')
    }
  ]
};

/**
 * Verificar que o sistema faz o que deveria e decidir o que espera a pessoa: a fila de aprovações, o que mudou no
 * código, o sistema rodando em ambiente autorizado e os riscos de segurança.
 */
const QUALITY: NavArea = {
  id: 'quality',
  label: 'Qualidade',
  icon: <AppIcon name="quality" />,
  to: pathTo('qualityAssessments'),
  description: 'Decida o que espera você, revise o código, avalie o sistema em execução e procure riscos.',
  profiles: ['quality', 'engineering'],
  needsProjectNotice: 'Abra um projeto para liberar as telas de qualidade.',
  projectScoped: true,
  items: [
    {
      id: 'review',
      profiles: ['engineering', 'quality'],
      label: 'Para revisar',
      keywords: 'aprovar aprovação pendências decisões esperando fila histórico atividade trabalho operações',
      summary: 'O que espera a sua decisão',
      icon: <AppIcon name="approvals" />,
      iconTone: 'warning',
      description: 'Execuções, passos do plano de modernização e planos de infraestrutura que esperam a sua decisão.',
      to: pathTo('review')
    },
    {
      id: 'quality',
      label: 'Revisão de código',
      needsProject: true,
      summary: 'Revisa o que mudou no código',
      keywords: 'code review alterações diff commit branch qualidade juízes',
      icon: <AppIcon name="review" />,
      iconTone: 'success',
      description: 'Revisa o que mudou no git, só leitura, com evidências e o que não pôde ser verificado.',
      to: pathTo('quality'),
      end: true
    },
    {
      id: 'assessments',
      profiles: ['quality'],
      label: 'Avaliações do sistema',
      needsProject: true,
      summary: 'Leia e teste o sistema rodando',
      keywords: 'testes e2e navegador ambiente homologação rotas telas endpoints mapa plano cenários credenciais',
      icon: <AppIcon name="assessment" />,
      iconTone: 'info',
      description:
        'O ambiente de teste, o mapa do que o sistema tem e, depois, o plano de testes que você aprova antes de qualquer execução.',
      to: pathTo('qualityAssessments'),
      layout: 'workspace'
    },
    {
      id: 'security',
      profiles: ['engineering'],
      label: 'Segurança',
      needsProject: true,
      summary: 'Procura segredos e riscos',
      keywords: 'engenharia',
      icon: <AppIcon name="security" />,
      iconTone: 'danger',
      description: 'Procura segredos e riscos no projeto e propõe a correção.',
      to: pathTo('security')
    }
  ]
};

/** O que o aplicativo alcança fora dele: as ferramentas da equipe, as contas de nuvem e o banco do projeto. */
const CONNECTIONS: NavArea = {
  id: 'connections',
  label: 'Conexões',
  icon: <AppIcon name="connections" />,
  to: pathTo('connections'),
  description: 'As ferramentas, as contas de nuvem e o banco de dados que o Spock Studio pode consultar.',
  keywords: 'integrações serviços nuvem banco inteligência',
  needsProjectNotice: 'Abra um projeto para liberar o Banco de dados.',
  items: [
    {
      id: 'connections-hub',
      label: 'Visão geral',
      keywords: 'conexões saúde estado conferir funcionando inteligência',
      summary: 'O que está conectado e como está',
      icon: <AppIcon name="connections" />,
      description: 'Todas as conexões em um lugar, com o estado de cada uma e como corrigir o que falhou.',
      to: pathTo('connections'),
      end: true
    },
    {
      id: 'integrations',
      label: 'Serviços',
      keywords: 'github jira ferramentas conexões integrações inteligência',
      summary: 'Ferramentas, como GitHub e Jira',
      icon: <AppIcon name="service" />,
      description: 'Conecte as ferramentas da equipe, como GitHub e Jira, e decida o que cada projeto pode ler.',
      technical: 'Integrações GitHub Jira',
      to: pathTo('integrations')
    },
    {
      id: 'cloud',
      label: 'Nuvem',
      summary: 'Contas de nuvem para consulta',
      icon: <AppIcon name="cloud" />,
      description: 'Contas de nuvem que o projeto pode consultar.',
      technical: 'Conexões cloud AWS Azure Google',
      keywords: 'conexões inteligência',
      to: pathTo('cloud')
    },
    {
      id: 'database',
      profiles: ['engineering'],
      label: 'Banco de dados',
      needsProject: true,
      summary: 'Consultas, diagrama e conexões',
      technical: 'SQL DBA ER',
      keywords:
        'banco credenciais senha cofre consulta SQL postgres mysql dbhub MCP somente leitura esquema tabelas engenharia',
      icon: <AppIcon name="database" />,
      description: 'Explore o esquema, rode consultas de leitura, veja o diagrama de relações e ligue o banco à IDE.',
      to: pathTo('projectDatabase'),
      layout: 'workspace'
    }
  ]
};

/** Preferências do aplicativo. Modelos de IA ficam só em Inteligência: uma entrada, um lugar. */
const SETTINGS: NavArea = {
  id: 'settings',
  label: 'Configurações',
  icon: <AppIcon name="settings" />,
  to: pathTo('settingsGeneral'),
  description: 'Preferências do aplicativo neste computador.',
  alsoOwns: [paths.settings, paths.settingsAi],
  items: [
    {
      id: 'settings-general',
      group: 'Aplicativo',
      label: 'Geral',
      summary: 'Como o app se comporta',
      keywords: 'iniciar abrir último projeto comportamento tema',
      icon: <AppIcon name="settings" />,
      description: 'Como o Spock Studio se comporta ao abrir neste computador.',
      to: pathTo('settingsGeneral')
    },
    {
      id: 'settings-language',
      group: 'Aplicativo',
      label: 'Idioma',
      summary: 'Interface e agentes',
      icon: <AppIcon name="language" />,
      description: 'Idioma da interface e preferência separada para respostas dos agentes.',
      to: pathTo('settingsLanguage')
    },
    {
      id: 'settings-notifications',
      group: 'Aplicativo',
      label: 'Notificações',
      summary: 'Avisos do sistema operacional',
      icon: <AppIcon name="notification" />,
      description: 'Aprovação pendente, falha de rotina e sincronização.',
      to: pathTo('settingsNotifications')
    },
    {
      id: 'settings-updates',
      group: 'Aplicativo',
      label: 'Atualizações',
      summary: 'Versão e canal de release',
      icon: <AppIcon name="update" />,
      description: 'Versão instalada e checagem manual de novas releases.',
      to: pathTo('settingsUpdates')
    },
    {
      id: 'settings-diagnostics',
      group: 'Suporte',
      label: 'Diagnóstico',
      summary: 'O estado do app e o registro',
      icon: <AppIcon name="diagnostics" />,
      description: 'O estado do motor e o registro para suporte.',
      to: pathTo('settingsDiagnostics')
    },
    {
      id: 'settings-about',
      group: 'Suporte',
      label: 'Sobre',
      summary: 'Versão e licenças',
      icon: <AppIcon name="about" />,
      description: 'Versão, licenças e o que o nome quer dizer.',
      to: pathTo('settingsAbout')
    }
  ]
};

/** Na ordem da sidebar. As Configurações ficam no pé: são preferência do aplicativo, não tela de trabalho. */
export const WORK_AREAS: readonly NavArea[] = [HOME, INTELLIGENCE, PROJECTS, QUALITY, CONNECTIONS];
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
 * Como a tela aberta ocupa a área de trabalho; uma rota fora do menu é sempre página. Vale o item de prefixo mais
 * específico: o resumo do projeto está em `/projeto` e não pode falar pela tela de banco, que está sob ele.
 */
export function layoutOf(pathname: string): 'page' | 'workspace' {
  // A Home é a conversa: ocupa a área inteira, com o histórico rolando por dentro e o campo fixo embaixo.
  if (pathname === HOME.to) return 'workspace';
  let best: { layout: NavItem['layout']; length: number } | null = null;
  for (const area of AREAS) {
    for (const item of area.items) {
      const owners: { prefix: string | undefined; layout: NavItem['layout'] }[] = [
        { prefix: item.to, layout: item.layout },
        ...(item.tabs ?? []).map((tab) => ({ prefix: tab.to, layout: tab.layout ?? item.layout }))
      ];
      for (const { prefix, layout } of owners) {
        if (prefix && isWithin(pathname, prefix) && (best === null || prefix.length > best.length)) {
          best = { layout, length: prefix.length };
        }
      }
    }
  }
  return best?.layout ?? 'page';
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

/** Conexões que pedem correção: o número fica na área Conexões e no item Visão geral. */
export function describeConnectionAttention(count: number): NavItem['activity'] {
  return count > 0 ? { text: String(count), label: attentionLabel(count), tone: 'warning' } : undefined;
}

/**
 * O aviso de uma área é o do primeiro item dela que tem um. Vale sobre as áreas que o menu mostra: uma área não avisa o
 * que o perfil não acha lá dentro.
 */
export function areaNotices(
  areas: readonly NavArea[],
  badges: Readonly<Record<string, NavItem['activity']>>
): Partial<Record<AreaId, NavItem['activity']>> {
  const notices: Partial<Record<AreaId, NavItem['activity']>> = {};
  for (const area of areas) {
    const notice = area.items.map((item) => badges[item.id]).find(Boolean);
    if (notice) notices[area.id] = notice;
  }
  return notices;
}

/** Sem lista de perfis, todos veem; com ela, basta um perfil escolhido estar nela. */
export function visibleTo(
  entry: { profiles?: readonly UsageProfileId[] },
  profiles: readonly UsageProfileId[]
): boolean {
  return !entry.profiles || entry.profiles.some((id) => profiles.includes(id));
}

export interface Navigation {
  /** As áreas de trabalho que o menu mostra, já com as telas filtradas. */
  work: readonly NavArea[];
  settings: NavArea;
  /** A área como o menu a mostra; uma área fora dos perfis (aberta por um link da conversa) aparece inteira. */
  shown: (area: NavArea) => NavArea;
}

/**
 * O menu de quem escolheu estes perfis: a união do que cada um vê. Cada área e cada tela existe uma vez só nas definições
 * acima, então perfis que se sobrepõem não repetem nada. A Home e as Configurações são de todos. Sem escolha (o portão da
 * primeira abertura impede isso na janela), nada é escondido.
 */
export function navigationFor(chosen: readonly UsageProfileId[]): Navigation {
  const profiles = chosen.length > 0 ? chosen : USAGE_PROFILE_IDS;
  const filtered = (area: NavArea): NavArea => {
    const items = area.items.filter((item) => visibleTo(item, profiles));
    // A área abre numa tela que o perfil vê: se a de partida saiu do menu dele, vale a primeira que ficou.
    const opensOnShown = items.length === 0 || items.some((item) => item.to === area.to);
    return { ...area, items, to: opensOnShown ? area.to : (items.find((item) => item.to)?.to ?? area.to) };
  };
  const work = WORK_AREAS.filter((area) => visibleTo(area, profiles))
    .map(filtered)
    .filter((area) => area.id === 'home' || area.items.length > 0);
  return {
    work,
    settings: filtered(SETTINGS),
    shown: (area) => (area.id === 'settings' ? filtered(area) : (work.find((item) => item.id === area.id) ?? area))
  };
}
