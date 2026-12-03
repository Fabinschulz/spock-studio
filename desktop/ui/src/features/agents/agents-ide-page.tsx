import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { Page } from '@/shared/components';
import { useMemo } from 'react';

import { IdeConnectionSection } from './components/ide-connection-section';
import { IdeDiagnosticsSection } from './components/ide-diagnostics-section';
import { createAgentApi } from './service/agent-api';

/**
 * Aba "Usar na IDE": configurar o MCP (orientação) e acompanhar o diagnóstico.
 * Pedir a um agente local fica na aba irmã — mesmo item de menu, trabalhos distintos.
 */
export function AgentsIdePage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const api = useMemo(() => createAgentApi(client), [client]);

  return (
    <Page
      title="Usar na IDE"
      meta="MCP"
      description="Ligue o Spock na ferramenta de IA que você já usa. Ela consulta só o projeto aberto."
      details="A IDE só lê. Mudanças no projeto continuam passando pelo Harness, com plano e aprovação."
      width="wide"
    >
      <IdeConnectionSection api={api} project={project} />
      <IdeDiagnosticsSection api={api} project={project} />
    </Page>
  );
}
