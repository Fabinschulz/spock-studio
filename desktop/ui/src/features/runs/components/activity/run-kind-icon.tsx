import { AppIcon } from '@/shared/components';

import type { ReactNode } from 'react';

const ICONS: Record<string, ReactNode> = {
  apply: <AppIcon name="apply" size="inherit" />,
  validate: <AppIcon name="review" size="inherit" />,
  revert: <AppIcon name="revert" size="inherit" />,
  workflow: <AppIcon name="engineering" size="inherit" />,
  agent: <AppIcon name="agent" size="inherit" />,
  security: <AppIcon name="security" size="inherit" />,
  idea: <AppIcon name="idea" size="inherit" />,
  infrastructure: <AppIcon name="infrastructure" size="inherit" />,
  assistant: <AppIcon name="assistant" size="inherit" />,
  investigation: <AppIcon name="search" size="inherit" />,
  routine: <AppIcon name="routine" size="inherit" />,
  assessment: <AppIcon name="assessment" size="inherit" />
};

/** O ícone do tipo da execução; um tipo novo do motor, que a interface ainda não conhece, usa o ícone genérico. */
export function runKindIcon(kind: string): ReactNode {
  return ICONS[kind] ?? <AppIcon name="run" size="inherit" />;
}
