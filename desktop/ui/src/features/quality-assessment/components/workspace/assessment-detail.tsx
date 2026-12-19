import type { EngineClient } from '@/shared/api';
import { ResourceView, StatusChip, TabStrip, tabId, tabPanelId } from '@/shared/components';
import { useCallback, useState } from 'react';

import { assessmentStateLabel, kindLabel } from '../../domain/labels';
import type { AssessmentTab } from '../../domain/stages';
import { useAssessment } from '../../hooks/use-assessments';
import styles from './workspace.module.scss';
import commonStyles from '../common/common.module.scss';
import { DataPanel } from '../data/data-panel';
import { ExecutionPanel } from '../execution/execution-panel';
import { MapPanel } from '../overview/map-panel';
import { NO_APPROVAL, type PlanApprovalState } from '../../domain/approval';
import { PlanPanel } from '../plan/plan-panel';
import { ReportPanel } from '../report/report-panel';
import { StageRail } from './stage-rail';
import { SummaryPanel } from '../overview/summary-panel';

type TabId = AssessmentTab;

const TABS = [
  { id: 'summary', label: 'Resumo' },
  { id: 'map', label: 'Mapa do sistema' },
  { id: 'plan', label: 'Plano' },
  { id: 'data', label: 'Dados de teste' },
  { id: 'execution', label: 'Execução' },
  { id: 'report', label: 'Relatório' }
] as const;

const STRIP_ID = 'quality-assessment';

interface AssessmentDetailProps {
  client: EngineClient;
  projectId: string;
  assessmentId: string;
  /** Uma ação mudou a avaliação: a lista ao lado também precisa ler de novo. */
  onChanged: () => void;
  onRemoved: () => void;
}

/** Uma avaliação aberta, em abas: o resumo (ambiente, credenciais, etapas), o mapa do sistema, o plano de testes, a execução e o relatório. */
export function AssessmentDetail({ client, projectId, assessmentId, onChanged, onRemoved }: AssessmentDetailProps) {
  const [tab, setTab] = useState<TabId>('summary');
  const resource = useAssessment(client, projectId, assessmentId);
  // O id da execução que esta tela começou, para acompanhá-la; ao reabrir a avaliação ele não existe e só o resultado aparece.
  const [runId, setRunId] = useState<string | null>(null);
  const [liveView, setLiveView] = useState(false);
  // O que a pessoa aprovou no plano mora aqui, e não na aba: trocar de aba e voltar não a faz aprovar de novo.
  const [approval, setApproval] = useState<PlanApprovalState>(NO_APPROVAL);
  const reload = resource.reload;
  const onFinished = useCallback(() => {
    reload();
    onChanged();
  }, [reload, onChanged]);

  return (
    <ResourceView resource={resource} loading="Lendo a avaliação…" fallbackError="Não foi possível ler a avaliação.">
      {(view) => (
        <>
          <div className={commonStyles.stack}>
            <div className={styles.header}>
              <h2 className={styles.title} title={view.assessment.environment.baseUrl}>
                {view.assessment.environment.baseUrl}
              </h2>
              <StatusChip>{kindLabel(view.assessment.environment.kind)}</StatusChip>
              <StatusChip tone={view.assessment.state === 'open' ? 'success' : 'neutral'}>
                {assessmentStateLabel(view.assessment.state)}
              </StatusChip>
            </div>
            <StageRail stages={view.assessment.stages} cancelled={view.assessment.state !== 'open'} onGo={setTab} />
            <TabStrip<TabId> id={STRIP_ID} aria-label="Partes da avaliação" tabs={TABS} value={tab} onChange={setTab} />
          </div>
          <div role="tabpanel" id={tabPanelId(STRIP_ID, tab)} aria-labelledby={tabId(STRIP_ID, tab)}>
            {tab === 'summary' ? (
              <SummaryPanel
                client={client}
                projectId={projectId}
                view={view}
                onChanged={() => {
                  resource.reload();
                  onChanged();
                }}
                onRemoved={onRemoved}
              />
            ) : tab === 'map' ? (
              <MapPanel
                client={client}
                projectId={projectId}
                assessmentId={assessmentId}
                closed={view.assessment.state !== 'open'}
              />
            ) : tab === 'plan' ? (
              <PlanPanel
                client={client}
                projectId={projectId}
                view={view}
                approval={approval}
                onApproval={setApproval}
                onStarted={(id, live) => {
                  setRunId(id);
                  setLiveView(live);
                  setTab('execution');
                }}
                onChanged={() => {
                  resource.reload();
                  onChanged();
                }}
              />
            ) : tab === 'data' ? (
              <DataPanel
                client={client}
                projectId={projectId}
                assessmentId={assessmentId}
                closed={view.assessment.state !== 'open'}
                onChanged={() => {
                  resource.reload();
                  onChanged();
                }}
              />
            ) : tab === 'report' ? (
              <ReportPanel client={client} projectId={projectId} assessmentId={assessmentId} />
            ) : (
              <ExecutionPanel
                client={client}
                projectId={projectId}
                assessmentId={assessmentId}
                runId={runId}
                liveView={liveView}
                onFinished={onFinished}
              />
            )}
          </div>
        </>
      )}
    </ResourceView>
  );
}
