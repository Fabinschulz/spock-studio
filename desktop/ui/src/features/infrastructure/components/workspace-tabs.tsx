import { AppIcon, TabStrip, type TabStripItem } from '@/shared/components';

export type InfrastructureWorkspace = 'overview' | 'design' | 'operate';

/** O prefixo que liga cada aba ao seu painel (`tabId` e `tabPanelId`). */
export const INFRA_TABS_ID = 'infra';

const TABS: readonly TabStripItem<InfrastructureWorkspace>[] = [
  { id: 'overview', label: 'Visão geral', icon: <AppIcon name="overview" size="inherit" /> },
  { id: 'design', label: 'Desenhar', icon: <AppIcon name="draw" size="inherit" /> },
  { id: 'operate', label: 'Operar', icon: <AppIcon name="infrastructure" size="inherit" /> }
];

interface WorkspaceTabsProps {
  value: InfrastructureWorkspace;
  onChange: (workspace: InfrastructureWorkspace) => void;
}

/** Abas locais da tela: cortam o scroll sem criar rotas novas. Sem projeto aberto, o painel de Desenhar e Operar diz o que falta. */
export function WorkspaceTabs({ value, onChange }: WorkspaceTabsProps) {
  return (
    <TabStrip id={INFRA_TABS_ID} aria-label="Áreas de infraestrutura" tabs={TABS} value={value} onChange={onChange} />
  );
}
