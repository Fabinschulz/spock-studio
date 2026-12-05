import { pathTo } from '@/shared/routing';
import {
  AgentTeamIcon,
  ChartWaveIcon,
  CheckRectangleIcon,
  CpuIcon,
  PlayIcon,
  PlugIcon,
  WorkflowIcon
} from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

/** Telas que a pessoa pode fixar na barra para ir direto ao trabalho do dia. */
export type PinnedScreenId =
  | 'runs'
  | 'routines'
  | 'review'
  | 'usage'
  | 'agentsIde'
  | 'integrations'
  | 'connectionsModels';

export interface PinnableScreen {
  id: PinnedScreenId;
  label: string;
  description: string;
  to: string;
  icon: ReactNode;
}

export const PINNABLE_SCREENS: readonly PinnableScreen[] = [
  {
    id: 'runs',
    label: 'Execuções',
    description: 'Histórico e acompanhamento do que rodou.',
    to: pathTo('runs'),
    icon: <PlayIcon fontSize="small" />
  },
  {
    id: 'routines',
    label: 'Rotinas',
    description: 'Sequências reutilizáveis de leituras do projeto.',
    to: pathTo('routines'),
    icon: <WorkflowIcon fontSize="small" />
  },
  {
    id: 'review',
    label: 'Para revisar',
    description: 'O que espera a sua decisão.',
    to: pathTo('review'),
    icon: <CheckRectangleIcon fontSize="small" />
  },
  {
    id: 'usage',
    label: 'Uso de modelos',
    description: 'Tokens e custo estimado por projeto.',
    to: pathTo('usage'),
    icon: <ChartWaveIcon fontSize="small" />
  },
  {
    id: 'agentsIde',
    label: 'Usar na IDE',
    description: 'Ligar o Spock na ferramenta de IA (MCP).',
    to: pathTo('agentsIde'),
    icon: <AgentTeamIcon fontSize="small" />
  },
  {
    id: 'integrations',
    label: 'Serviços',
    description: 'GitHub, Jira e o que cada projeto pode ler.',
    to: pathTo('integrations'),
    icon: <PlugIcon fontSize="small" />
  },
  {
    id: 'connectionsModels',
    label: 'Modelos de IA',
    description: 'Provedores, chaves e limites de tokens.',
    to: pathTo('connectionsModels'),
    icon: <CpuIcon fontSize="small" />
  }
];

export const PINNABLE_BY_ID = Object.fromEntries(PINNABLE_SCREENS.map((screen) => [screen.id, screen])) as Record<
  PinnedScreenId,
  PinnableScreen
>;

/** Primeira visita: as três telas de operação que mais combinam com o fluxo diário. */
export const DEFAULT_PINNED_SCREENS: readonly PinnedScreenId[] = ['runs', 'routines', 'review'];

export const MAX_PINNED_SCREENS = 8;