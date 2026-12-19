import { pathTo } from '@/shared/routing';
import { AppIcon } from '@/shared/components';

import type { NavArea } from '../types';

/** Modelos, agentes, regras, rotinas e consumo: a IA que amplifica o que a pessoa já usa. */
export const INTELLIGENCE: NavArea = {
  id: 'intelligence',
  label: 'Inteligência',
  icon: <AppIcon name="brain" />,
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
