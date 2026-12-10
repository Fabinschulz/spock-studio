import {
  BoardIcon,
  BoltIcon,
  ChartBarIcon,
  ChatIcon,
  CheckCircleIcon,
  CloudIcon,
  CodeIcon,
  IdeaIcon,
  PlayIcon,
  ReloadIcon,
  RobotIcon,
  SearchIcon,
  ShieldIcon
} from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

const ICONS: Record<string, ReactNode> = {
  apply: <BoltIcon />,
  validate: <CheckCircleIcon />,
  revert: <ReloadIcon />,
  workflow: <CodeIcon />,
  agent: <RobotIcon />,
  security: <ShieldIcon />,
  idea: <IdeaIcon />,
  infrastructure: <CloudIcon />,
  assistant: <ChatIcon />,
  investigation: <SearchIcon />,
  routine: <PlayIcon />,
  assessment: <ChartBarIcon />
};

/** O ícone do tipo da execução; um tipo novo do motor, que a interface ainda não conhece, usa o ícone genérico. */
export function runKindIcon(kind: string): ReactNode {
  return ICONS[kind] ?? <BoardIcon />;
}
