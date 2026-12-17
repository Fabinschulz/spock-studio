import { useMcpStatus } from '@/features/agents';
import { NoProjectState, useProjectSelectionContext, type SelectedProject } from '@/features/project-selection';
import { useModelConfigured } from '@/features/settings';
import type { EngineClient } from '@/shared/api';
import { readHandoffBootId } from '@/shared/routing';
import { useLocation } from 'react-router';

import { ContextReviewPanel } from './components/context-review-panel';
import { EngineeringRequestForm } from './components/engineering-request-form';
import { EngineeringRequestLayout } from './components/engineering-request-layout';
import { ProjectContextBanner } from './components/project-context-banner';
import { useContextReview } from './hooks/use-context-review';
import { useStartEngineeringRequest } from './hooks/use-start-engineering-request';

interface EngineeringRequestPageProps {
  client: EngineClient;
}

const DESCRIPTION_WITH_PROJECT = 'Descoberta do projeto, impacto e evidências antes de gravar nada.';
const DETAILS_WITH_PROJECT =
  'Stacks e trechos vêm da leitura do repositório. Nada é gravado sem a sua aprovação na tela de execução.';
const DESCRIPTION_WITHOUT_PROJECT = 'Abra o projeto onde o impacto será analisado.';
const DETAILS_WITHOUT_PROJECT = 'O motor trabalha fora do repositório até você aprovar o resultado na execução.';

export function EngineeringRequestPage({ client }: EngineeringRequestPageProps) {
  const { selected } = useProjectSelectionContext();

  if (!selected) {
    return (
      <EngineeringRequestLayout
        description={DESCRIPTION_WITHOUT_PROJECT}
        meta="Engenharia"
        details={DETAILS_WITHOUT_PROJECT}
      >
        <NoProjectState />
      </EngineeringRequestLayout>
    );
  }

  return <EngineeringRequestPageWithProject client={client} projectId={selected.projectId} project={selected} />;
}

function EngineeringRequestPageWithProject({
  client,
  projectId,
  project
}: {
  client: EngineClient;
  projectId: string;
  project: SelectedProject;
}) {
  const { state } = useLocation();
  const { submit, busy, error } = useStartEngineeringRequest(
    client,
    projectId,
    undefined,
    readHandoffBootId(state) ?? undefined
  );
  const modelConfigured = useModelConfigured(client);
  const mcp = useMcpStatus(client, projectId);
  const context = useContextReview(client, projectId);

  return (
    <EngineeringRequestLayout
      description={DESCRIPTION_WITH_PROJECT}
      meta={`Engenharia (${project.displayName})`}
      details={DETAILS_WITH_PROJECT}
    >
      <ProjectContextBanner project={project} />
      <EngineeringRequestForm
        busy={busy}
        error={error}
        modelConfigured={modelConfigured}
        mcp={mcp}
        onSubmit={submit}
        reviewing={context.state.status === 'loading'}
        onReview={(goal) => void context.review(goal)}
      />
      <ContextReviewPanel state={context.state} />
    </EngineeringRequestLayout>
  );
}
