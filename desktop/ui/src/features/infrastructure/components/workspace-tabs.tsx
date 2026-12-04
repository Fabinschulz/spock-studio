import { cn } from '@/shared/utils';

import styles from '../infrastructure-page.module.scss';

export type InfrastructureWorkspace = 'overview' | 'design' | 'operate';

const TABS: { id: InfrastructureWorkspace; label: string; hint: string }[] = [
  { id: 'overview', label: 'Visão geral', hint: 'Ciclo, ferramenta e conexões' },
  { id: 'design', label: 'Desenhar', hint: 'Gerar arquivos .tf' },
  { id: 'operate', label: 'Operar', hint: 'State, validar, planejar e aplicar' }
];

interface WorkspaceTabsProps {
  value: InfrastructureWorkspace;
  onChange: (workspace: InfrastructureWorkspace) => void;
  /** Sem projeto, Desenhar e Operar ficam desabilitados. */
  projectOpen: boolean;
}

/** Abas locais da tela: cortam o scroll sem criar rotas novas. */
export function WorkspaceTabs({ value, onChange, projectOpen }: WorkspaceTabsProps) {
  return (
    <div className={styles.workspaceTabs} role="tablist" aria-label="Áreas de infraestrutura">
      {TABS.map((tab) => {
        const disabled = tab.id !== 'overview' && !projectOpen;
        return (
          <button
            key={tab.id}
            type="button"
            role="tab"
            id={`infra-tab-${tab.id}`}
            aria-selected={value === tab.id}
            aria-controls={`infra-panel-${tab.id}`}
            aria-describedby={`infra-tab-hint-${tab.id}`}
            disabled={disabled}
            className={cn(styles.workspaceTab, value === tab.id && styles.workspaceTabActive)}
            onClick={() => onChange(tab.id)}
          >
            <span className={styles.workspaceTabLabel}>{tab.label}</span>
            <span id={`infra-tab-hint-${tab.id}`} className={styles.workspaceTabHint}>
              {tab.hint}
            </span>
          </button>
        );
      })}
    </div>
  );
}
