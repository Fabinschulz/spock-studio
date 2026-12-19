import { tabId, tabPanelId } from '@/shared/components/ui';
import type { ReactNode } from 'react';

import type { ExecutionTab } from '../../domain/execution-layout';
import styles from './execution-tab-panel.module.scss';

export const TABS_ID = 'execucao';

/**
 * Os painéis ficam montados e os inativos escondidos: o ambiente da tarefa e o cartão do agente guardam estado. Sem abas
 * (só o Resumo existe) o conteúdo aparece sem moldura.
 */
export function ExecutionTabPanel({
  id,
  active,
  tabbed,
  children
}: {
  id: ExecutionTab;
  active: boolean;
  tabbed: boolean;
  children: ReactNode;
}) {
  if (!tabbed) return <>{children}</>;
  return (
    <div
      role="tabpanel"
      id={tabPanelId(TABS_ID, id)}
      aria-labelledby={tabId(TABS_ID, id)}
      hidden={!active}
      className={styles.panel}
    >
      {children}
    </div>
  );
}
