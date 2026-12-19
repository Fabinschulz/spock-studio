import { pathTo } from '@/shared/routing';
import { AppIcon } from '@/shared/components';

import type { NavArea } from '../types';

/** O que o aplicativo alcança fora dele: as ferramentas da equipe e as contas de nuvem. */
export const CONNECTIONS: NavArea = {
  id: 'connections',
  label: 'Conexões',
  icon: <AppIcon name="connections" />,
  to: pathTo('connections'),
  description: 'As ferramentas da equipe e as contas de nuvem que o Spock Studio pode consultar.',
  keywords: 'integrações serviços nuvem inteligência',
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
    }
  ]
};
