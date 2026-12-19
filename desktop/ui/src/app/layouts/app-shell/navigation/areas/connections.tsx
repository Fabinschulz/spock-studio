import { pathTo } from '@/shared/routing';
import { AppIcon } from '@/shared/components';

import type { NavArea } from '../types';

/** O que o aplicativo alcança fora dele: as ferramentas da equipe, as contas de nuvem e o banco do projeto. */
export const CONNECTIONS: NavArea = {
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
