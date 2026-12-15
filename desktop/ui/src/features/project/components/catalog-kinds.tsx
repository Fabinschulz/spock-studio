import {
  AssignmentIcon,
  BoltIcon,
  LayersIcon,
  PlugIcon,
  RobotIcon,
  SettingIcon,
  SparkIcon,
  WorkflowIcon
} from '@mariliz/ui-kit';
import { type ReactNode } from 'react';

export interface KindInfo {
  kind: string;
  /** O título do grupo, com a explicação entre parênteses. */
  title: string;
  icon: ReactNode;
}

/** Um tipo novo do motor aparece depois, com o nome que veio. */
export const GROUPS: KindInfo[] = [
  { kind: 'agent', title: 'Agentes (assistentes de IA)', icon: <RobotIcon /> },
  { kind: 'skill', title: 'Skills (instruções prontas)', icon: <SparkIcon /> },
  { kind: 'rule', title: 'Regras', icon: <AssignmentIcon /> },
  { kind: 'hook', title: 'Hooks (checagens automáticas)', icon: <BoltIcon /> },
  { kind: 'tool', title: 'Conexões com a IDE', icon: <PlugIcon /> },
  { kind: 'specification', title: 'Ciclo de especificação', icon: <WorkflowIcon /> },
  { kind: 'config', title: 'Declaração do projeto', icon: <SettingIcon /> }
];

export const kindInfo = (kind: string): KindInfo =>
  GROUPS.find((group) => group.kind === kind) ?? { kind, title: kind, icon: <LayersIcon /> };

/** "Agentes (assistentes de IA)" vira o nome curto e a explicação, para pesos diferentes no título. */
export function splitTitle(title: string): { name: string; aside: string | null } {
  const match = /^(.+?) \((.+)\)$/.exec(title);
  return match ? { name: match[1] ?? title, aside: match[2] ?? null } : { name: title, aside: null };
}
