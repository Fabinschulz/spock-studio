import { AppIcon } from '@/shared/components';

import { type ReactNode } from 'react';

export interface KindInfo {
  kind: string;
  /** O título do grupo, com a explicação entre parênteses. */
  title: string;
  icon: ReactNode;
}

/** Um tipo novo do motor aparece depois, com o nome que veio. */
export const GROUPS: KindInfo[] = [
  { kind: 'agent', title: 'Agentes (assistentes de IA)', icon: <AppIcon name="agent" size="inherit" /> },
  { kind: 'skill', title: 'Skills (instruções prontas)', icon: <AppIcon name="intelligence" size="inherit" /> },
  { kind: 'rule', title: 'Regras', icon: <AppIcon name="rule" size="inherit" /> },
  { kind: 'hook', title: 'Hooks (checagens automáticas)', icon: <AppIcon name="automation" size="inherit" /> },
  { kind: 'tool', title: 'Conexões com a IDE', icon: <AppIcon name="connections" size="inherit" /> },
  { kind: 'specification', title: 'Ciclo de especificação', icon: <AppIcon name="cycle" size="inherit" /> },
  { kind: 'config', title: 'Declaração do projeto', icon: <AppIcon name="settings" size="inherit" /> }
];

export const kindInfo = (kind: string): KindInfo =>
  GROUPS.find((group) => group.kind === kind) ?? { kind, title: kind, icon: <AppIcon name="catalog" size="inherit" /> };

/** "Agentes (assistentes de IA)" vira o nome curto e a explicação, para pesos diferentes no título. */
export function splitTitle(title: string): { name: string; aside: string | null } {
  const match = /^(.+?) \((.+)\)$/.exec(title);
  return match ? { name: match[1] ?? title, aside: match[2] ?? null } : { name: title, aside: null };
}
