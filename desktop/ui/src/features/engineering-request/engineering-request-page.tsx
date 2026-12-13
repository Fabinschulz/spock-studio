import { useMcpStatus } from '@/features/agents';
import { NoProjectState, useProjectSelectionContext, type SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';

import { ContextReviewPanel } from './components/context-review-panel';
import { EngineeringRequestForm } from './components/engineering-request-form';
import { EngineeringRequestLayout } from './components/engineering-request-layout';
import { ProjectContextBanner } from './components/project-context-banner';
import { useContextReview } from './hooks/use-context-review';
import { useModelConfigured } from './hooks/use-model-configured';
import { useStartEngineeringRequest } from './hooks/use-start-engineering-request';

interface EngineeringRequestPageProps {
  client: EngineClient;
}

const DESCRIPTION_WITH_PROJECT =
  'Stacks e evidências vêm da descoberta do projeto; nada é gravado no repositório sem a sua aprovação.';
const DESCRIPTION_WITHOUT_PROJECT =
  'Abra o projeto onde o impacto será analisado. O motor executa fora do repositório até você aprovar na tela de execução.';

export function EngineeringRequestPage({ client }: EngineeringRequestPageProps) {
  const { selected } = useProjectSelectionContext();

  if (!selected) {
    return (
      <EngineeringRequestLayout description={DESCRIPTION_WITHOUT_PROJECT} meta="Engenharia">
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
  const { submit, busy, error } = useStartEngineeringRequest(client, projectId);
  const modelConfigured = useModelConfigured(client);
  const mcp = useMcpStatus(client, projectId);
  const context = useContextReview(client, projectId);

  return (
    <EngineeringRequestLayout description={DESCRIPTION_WITH_PROJECT} meta={`Engenharia · ${project.displayName}`}>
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
