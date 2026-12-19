import { executionPattern, pathTo, paths } from '@/shared/routing';
import { AppIcon } from '@/shared/components';

import type { NavArea } from '../types';

const EXECUTION_PREFIX = executionPattern.split('/:')[0] ?? '';

/**
 * O projeto, do código à gestão: cada perfil vê as suas telas, por isso a área não restringe perfil. O pedido de
 * engenharia continua com tela própria, mas fora da lista: a Home já o prepara e inicia na conversa.
 */
export const PROJECTS: NavArea = {
  id: 'projects',
  label: 'Projetos',
  icon: <AppIcon name="project" />,
  to: pathTo('project'),
  description:
    'O código, as regras da IA e o banco de dados do projeto aberto, o ciclo até a entrega e os prazos e riscos de todos os projetos.',
  keywords: 'engenharia gestão operações projeto trabalho código',
  alsoOwns: [paths.idea, paths.engineeringRequest, EXECUTION_PREFIX],
  needsProjectNotice: 'Abra um projeto para liberar as telas que dependem dele.',
  projectScoped: true,
  items: [
    {
      id: 'project',
      profiles: ['engineering'],
      group: 'Entender o código',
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
      group: 'Entender o código',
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
      group: 'Entender o código',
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
      id: 'database',
      profiles: ['engineering'],
      group: 'Entender o código',
      label: 'Banco de dados',
      needsProject: true,
      summary: 'Consultas, diagrama e conexões',
      technical: 'SQL DBA ER',
      keywords:
        'banco credenciais senha cofre consulta SQL postgres mysql dbhub MCP somente leitura esquema tabelas engenharia conexões',
      icon: <AppIcon name="database" />,
      description: 'Explore o esquema, rode consultas de leitura, veja o diagrama de relações e ligue o banco à IDE.',
      to: pathTo('projectDatabase'),
      layout: 'workspace'
    },
    {
      id: 'harness',
      profiles: ['engineering'],
      group: 'Preparar a IA',
      label: 'Regras e assistentes',
      needsProject: true,
      summary: 'Prepare e confira as regras da IA',
      technical: 'Harness',
      keywords: 'padrões do projeto engenharia inteligência preparar ia conexões',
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
