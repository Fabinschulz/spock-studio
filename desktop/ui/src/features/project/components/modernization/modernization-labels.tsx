import { AppIcon } from '@/shared/components';
import type { ProjectModernization } from '@/shared/schema';

import { type ReactNode } from 'react';

export type StepState = ProjectModernization['steps'][number];

export const STATUS: Record<
  StepState['status'],
  { label: string; tone: 'success' | 'danger' | 'warning' | 'neutral' }
> = {
  pending: { label: 'Aguardando você', tone: 'neutral' },
  approved: { label: 'Aprovado', tone: 'success' },
  rejected: { label: 'Recusado', tone: 'danger' },
  changed: { label: 'Mudou depois da decisão', tone: 'warning' }
};

export const PLAN_CHECKS = [
  'O plano caracteriza o comportamento de hoje antes de mudar qualquer coisa.',
  'Nenhuma reescrita aparece sem custo, risco e plano de convivência.',
  'Cada salto de versão segue o caminho de LTS em LTS, com a página oficial de mudanças incompatíveis.',
  'O passo que entrega uma funcionalidade do legado cita o par de modernização e só é concluído, por você, com os quatro portões passando.'
];

export const SUPPORT_ICON: Record<string, ReactNode> = {
  danger: <AppIcon name="error" size="inherit" />,
  warning: <AppIcon name="warning" size="inherit" />,
  info: <AppIcon name="info" size="inherit" />,
  success: <AppIcon name="info" size="inherit" />,
  neutral: <AppIcon name="info" size="inherit" />
};

/** Pedido pronto para colar no agente que tem o MCP do Spock; o roteiro completo vem da ferramenta. */
export const modernizationAgentPrompt = [
  'Use a ferramenta spock_modernization_plan_prepare do Spock para propor o plano de modernização deste projeto.',
  'Grave o plano onde a ferramenta indicar e confira com spock_modernization_plan_check até passar.',
  'Não mude o código: eu aprovo cada passo no Spock, e você só executa os aprovados quando eu pedir.'
].join('\n');
