import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { Workspace, WorkspaceList, WorkspacePanel, type WorkspaceListGroup } from '@/shared/components';
import type { AssessmentSummary } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { useState } from 'react';

import { kindLabel } from '../domain/labels';
import { useAssessments } from '../hooks/use-assessments';
import { AssessmentDetail } from './assessment-detail';
import { HistoryPanel } from './history-panel';
import { NewAssessmentForm } from './new-assessment-form';

const NEW = 'new';
const HISTORY = 'history';

interface AssessmentsWorkspaceProps {
  client: EngineClient;
  project: SelectedProject;
}

function groupsOf(assessments: readonly AssessmentSummary[]): WorkspaceListGroup[] {
  const groups: WorkspaceListGroup[] = [
    {
      id: 'start',
      label: 'Começar',
      items: [
        { id: NEW, label: 'Nova avaliação' },
        { id: HISTORY, label: 'Painel e histórico' }
      ]
    }
  ];
  if (assessments.length > 0) {
    groups.push({
      id: 'assessments',
      label: 'Avaliações',
      items: assessments.map((assessment) => ({
        id: assessment.id,
        label: assessment.baseUrl,
        detail: `${kindLabel(assessment.kind)} · ${formatEngineDate(assessment.createdAt)}${assessment.state === 'open' ? '' : ' · cancelada'}`
      }))
    });
  }
  return groups;
}

/**
 * Avaliações do sistema em execução, como área de trabalho: as avaliações do projeto numa lista ao lado e, no centro, a
 * criação de uma nova ou a avaliação escolhida. Nada aqui executa o sistema: ler o mapa só abre páginas.
 */
export function AssessmentsWorkspace({ client, project }: AssessmentsWorkspaceProps) {
  const list = useAssessments(client, project.projectId);
  const [chosen, setChosen] = useState<string | null>(null);
  const assessments = list.status === 'ready' ? list.value : [];
  // Sem escolha, abre a mais recente; sem nenhuma avaliação, abre o formulário.
  const current = chosen ?? assessments[0]?.id ?? NEW;
  const value =
    current === NEW || current === HISTORY || assessments.some((item) => item.id === current)
      ? current
      : (assessments[0]?.id ?? NEW);

  return (
    <Workspace
      title="Avaliações do sistema"
      meta={project.displayName}
      sidebarLabel="Avaliações"
      panelKey="quality-assessments"
      sidebar={<WorkspaceList label="Avaliações" groups={groupsOf(assessments)} value={value} onChange={setChosen} />}
    >
      <WorkspacePanel>
        {value === HISTORY ? (
          <HistoryPanel client={client} projectId={project.projectId} onOpen={setChosen} />
        ) : value === NEW ? (
          <NewAssessmentForm
            client={client}
            projectId={project.projectId}
            onCreated={(view) => {
              list.reload();
              setChosen(view.assessment.id);
            }}
          />
        ) : (
          <AssessmentDetail
            key={value}
            client={client}
            projectId={project.projectId}
            assessmentId={value}
            onChanged={list.reload}
            onRemoved={() => {
              list.reload();
              setChosen(NEW);
            }}
          />
        )}
      </WorkspacePanel>
    </Workspace>
  );
}
