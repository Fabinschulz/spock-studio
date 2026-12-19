import { NoProjectState, type SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { Page } from '@/shared/components/ui';
import { Fragment } from 'react';

import { CycleDetail } from './components/detail/cycle-detail';
import { CycleOverview } from './components/cycle-overview';

/** A tela única do ciclo: sem chave, a visão geral das tarefas; com a chave de uma tarefa, o detalhe dela. */
export function EngineeringCyclePage({
  client,
  project,
  taskKey
}: {
  client: EngineClient;
  project: SelectedProject | null;
  taskKey: string | null;
}) {
  if (!project) {
    return (
      <Page title="Ciclo de engenharia" meta="Engenharia">
        <NoProjectState />
      </Page>
    );
  }
  // A chave remonta a tela ao trocar de projeto ou de tarefa: nada de uma aparece, nem por um instante, na outra.
  return (
    <Fragment key={`${project.projectId}:${taskKey ?? ''}`}>
      {taskKey ? (
        <CycleDetail
          client={client}
          projectId={project.projectId}
          projectName={project.displayName}
          taskKey={taskKey}
        />
      ) : (
        <CycleOverview client={client} projectId={project.projectId} projectName={project.displayName} />
      )}
    </Fragment>
  );
}
