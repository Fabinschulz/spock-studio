import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { FilterChip, FilterChipRow, FilterToolbar, Page } from '@/shared/components';
import { readReturnTarget, returnDestination } from '@/shared/routing';
import { ArrowBackIcon, Button } from '@mariliz/ui-kit';
import { useMemo, useState } from 'react';
import { useLocation, useNavigate } from 'react-router';

import { IdeConnectionSection, type IdeReturn } from './components/ide-connection-section';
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
  const { state } = useLocation();
  const navigate = useNavigate();

  // Quem veio de outra tela configurar o MCP volta para ela, com o que já tinha escrito; quem veio pelo menu não tem origem.
  const returnTo = useMemo<IdeReturn | null>(() => {
    const target = readReturnTarget(state);
    if (!target) return null;
    return {
      label: target.label,
      go: () => {
        const destination = returnDestination(target);
        navigate(destination.path, { state: destination.state });
      }
    };
  }, [state, navigate]);

  return (
    <Page
      title="Usar na IDE"
      meta={panel === 'setup' ? 'Inteligência · Configurar MCP' : 'Inteligência · Diagnosticar'}
      description="Ligue o Spock na ferramenta de IA que você já usa. Ela consulta só o projeto aberto."
      details="A IDE só lê. Mudanças no projeto continuam passando pelo Harness, com plano e aprovação."
      width="wide"
      actions={
        returnTo ? (
          <Button
            type="button"
            variant="outlined"
            color="inherit"
            size="small"
            startIcon={<ArrowBackIcon aria-hidden="true" />}
            onClick={returnTo.go}
          >
            Voltar para {returnTo.label}
          </Button>
        ) : undefined
      }
    >
      <FilterToolbar>
        <FilterChipRow aria-label="Área da IDE">
          <FilterChip label="Configurar MCP" selected={panel === 'setup'} onClick={() => setPanel('setup')} />
          <FilterChip label="Diagnosticar" selected={panel === 'diagnostics'} onClick={() => setPanel('diagnostics')} />
        </FilterChipRow>
      </FilterToolbar>
      {panel === 'setup' ? <IdeConnectionSection api={api} project={project} returnTo={returnTo} /> : null}
      {panel === 'diagnostics' ? <IdeDiagnosticsSection api={api} project={project} /> : null}
    </Page>
  );
}
