import { TabStrip, type TabStripItem } from '@/shared/components';
import { DashboardIcon, PenIcon, ServerIcon } from '@mariliz/ui-kit';

export type InfrastructureWorkspace = 'overview' | 'design' | 'operate';

/** O prefixo que liga cada aba ao seu painel (`tabId` e `tabPanelId`). */
export const INFRA_TABS_ID = 'infra';

const TABS: readonly TabStripItem<InfrastructureWorkspace>[] = [
  { id: 'overview', label: 'Visão geral', icon: <DashboardIcon /> },
  { id: 'design', label: 'Desenhar', icon: <PenIcon /> },
  { id: 'operate', label: 'Operar', icon: <ServerIcon /> }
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
