import type { ReactNode } from 'react';

import styles from './WorkspacePanel.module.scss';

/**
 * O painel da área escolhida numa `Workspace` com lista lateral: ocupa o que sobra da altura e rola sozinho, então a janela
 * nunca rola. Cada módulo põe aqui o painel da área aberta.
 */
export function WorkspacePanel({ children }: { children: ReactNode }) {
  return <div className={styles.panel}>{children}</div>;
}
