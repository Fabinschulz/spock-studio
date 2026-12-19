import { createIntegrationApi } from '@/features/integrations';
import { ProjectPageFrame, type SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { useMemo } from 'react';

import { ManagementWorkspace } from './components/workspace/management-workspace';
import { createManagementApi } from './service/management-api';

export function ManagementPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const api = useMemo(() => createIntegrationApi(client), [client]);
  const management = useMemo(() => createManagementApi(client), [client]);

  return (
    <ProjectPageFrame project={project} title="Andamento">
      {(selected) => <ManagementWorkspace api={api} management={management} project={selected} />}
    </ProjectPageFrame>
  );
}
