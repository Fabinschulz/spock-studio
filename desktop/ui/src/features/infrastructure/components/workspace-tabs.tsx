import { TabStrip } from '@/shared/components';

export type InfrastructureWorkspace = 'overview' | 'design' | 'operate';

/** O prefixo que liga cada aba ao seu painel (`tabId` e `tabPanelId`). */
export const INFRA_TABS_ID = 'infra';

const TABS: readonly { id: InfrastructureWorkspace; label: string }[] = [
  { id: 'overview', label: 'Visão geral' },
  { id: 'design', label: 'Desenhar' },
  { id: 'operate', label: 'Operar' }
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
