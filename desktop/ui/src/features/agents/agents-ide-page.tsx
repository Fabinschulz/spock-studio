import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { FilterChip, FilterChipRow, FilterToolbar, Page } from '@/shared/components';
import { useMemo, useState } from 'react';

import { IdeConnectionSection } from './components/ide-connection-section';
import { IdeDiagnosticsSection } from './components/ide-diagnostics-section';
import { createAgentApi } from './service/agent-api';

/**
 * Aba "Usar na IDE": configurar o MCP (orientação) e acompanhar o diagnóstico.
 * Pedir a um agente local fica na aba irmã: mesmo item de menu, trabalhos distintos.
 */
type IdePanel = 'setup' | 'diagnostics';

export function AgentsIdePage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const api = useMemo(() => createAgentApi(client), [client]);
  const [panel, setPanel] = useState<IdePanel>('setup');

  return (
    <Page
      title="Usar na IDE"
      meta={panel === 'setup' ? 'Configurar MCP' : 'Diagnosticar'}
      description="Ligue o Spock na ferramenta de IA que você já usa. Ela consulta só o projeto aberto."
      details="A IDE só lê. Mudanças no projeto continuam passando pelo Harness, com plano e aprovação."
      width="wide"
    >
      <FilterToolbar>
        <FilterChipRow aria-label="Área da IDE">
          <FilterChip label="Configurar MCP" selected={panel === 'setup'} onClick={() => setPanel('setup')} />
          <FilterChip label="Diagnosticar" selected={panel === 'diagnostics'} onClick={() => setPanel('diagnostics')} />
        </FilterChipRow>
      </FilterToolbar>
      {panel === 'setup' ? <IdeConnectionSection api={api} project={project} /> : null}
      {panel === 'diagnostics' ? <IdeDiagnosticsSection api={api} project={project} /> : null}
    </Page>
  );
}
