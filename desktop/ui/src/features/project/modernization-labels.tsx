import type { ProjectModernization } from '@/shared/schema';
import { SeverityErrorIcon, SeverityInfoIcon, SeverityWarningIcon } from '@mariliz/ui-kit';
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
  'Cada salto de versão segue o caminho de LTS em LTS, com a página oficial de mudanças incompatíveis.'
];

export const SUPPORT_ICON: Record<string, ReactNode> = {
  danger: <SeverityErrorIcon fontSize="inherit" />,
  warning: <SeverityWarningIcon fontSize="inherit" />,
  info: <SeverityInfoIcon fontSize="inherit" />,
  success: <SeverityInfoIcon fontSize="inherit" />,
  neutral: <SeverityInfoIcon fontSize="inherit" />
};

/** Pedido pronto para colar no agente que tem o MCP do Spock; o roteiro completo vem da ferramenta. */
export const modernizationAgentPrompt = [
  'Use a ferramenta spock_modernization_plan_prepare do Spock para propor o plano de modernização deste projeto.',
  'Grave o plano onde a ferramenta indicar e confira com spock_modernization_plan_check até passar.',
  'Não mude o código: eu aprovo cada passo no Spock, e você só executa os aprovados quando eu pedir.'
].join('\n');
