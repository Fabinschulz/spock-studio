import { createIntegrationApi, type IntegrationApi } from '@/features/integrations';
import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { NoProjectState } from '@/features/project-selection';
import { Disclosure, EmptyState, MetricGrid, MetricItem, Page, PageSection, ResourceView } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import { useAsyncResource, useCopyToClipboard, type CopyState } from '@/shared/hooks';
import type { Connector, ProjectReport } from '@/shared/schema';
import { formatEngineDate, formatRecentDate, plural, runKindLabel, runStateLabel } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useMemo } from 'react';

import { MilestonesBody } from './components/delivery/milestones-section';
import { ForecastSection } from './components/delivery/forecast-section';
import { PeriodField } from './components/workspace/period-field';
import { FlowSection } from './components/delivery/flow-section';
import { RisksSection } from './components/records/risks-section';
import { reportToMarkdown } from './domain/report-markdown';
import { describeRiskChange } from './domain/risk-history-text';
import { usePeriod } from './hooks/use-period';
import styles from './management.module.scss';
import { createManagementApi, type ManagementApi } from './service/management-api';

/** O período conta semanas: a hora do fim não diz nada e só polui. */
const reportDay = (iso: string) => formatRecentDate(Date.parse(iso)).toLowerCase();

/** Tudo vem do motor; nenhuma frase é escrita por modelo. */
export function ReportPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const integrations = useMemo(() => createIntegrationApi(client), [client]);
  const management = useMemo(() => createManagementApi(client), [client]);

  if (!project) {
    return (
      <Page
        title="Relatório"
        meta="Projetos"
        description="O que aconteceu no período, a partir do que o motor leu e registrou."
        details="Uma seção sem dado diz o que falta, e não some. Nenhuma frase é escrita por modelo."
      >
        <NoProjectState />
      </Page>
    );
  }
  return (
    <ProjectReportView key={project.projectId} integrations={integrations} management={management} project={project} />
  );
}

function ProjectReportView({
  integrations,
  management,
  project
}: {
  integrations: IntegrationApi;
  management: ManagementApi;
  project: SelectedProject;
}) {
  const [weeks, setWeeks] = usePeriod();
  const load = useCallback(async () => {
    const [catalog, report] = await Promise.all([integrations.catalog(), management.report(project.projectId, weeks)]);
    return { connectors: catalog.connectors, report };
  }, [integrations, management, project.projectId, weeks]);
  const content = useAsyncResource(load);
  const { state, copy } = useCopyToClipboard({ resetAfterMs: 4000 });
  const ready = content.status === 'ready' ? content.value : null;

  return (
    <Page
      title="Relatório"
      meta="Projetos"
      description={`${project.displayName} · o que aconteceu no período.`}
      details="Montado a partir do que o motor leu e registrou. Uma seção sem dado diz o que falta, e não some."
      actions={
        <>
          <PeriodField weeks={weeks} onChange={setWeeks} />
          {ready ? (
            <Button
              variant="contained"
              onClick={() => void copy(reportToMarkdown(ready.report, kindLabeler(ready.connectors)))}
            >
              Copiar como Markdown
            </Button>
          ) : null}
        </>
      }
    >
      <ResourceView
        resource={content}
        loading="Montando o relatório…"
        fallbackError="Não foi possível montar o relatório."
      >
        {({ connectors, report }) => <ReportBody connectors={connectors} report={report} copyState={state} />}
      </ResourceView>
    </Page>
  );
}

const kindLabeler = (connectors: Connector[]) => (kind: string) =>
  connectors.flatMap((connector) => connector.dataKinds).find((entry) => entry.id === kind)?.label ?? kind;

/** As seções seguem a ordem das abas do Andamento; uma sem dado diz o que falta, e não some. */
function ReportBody({
  connectors,
  report,
  copyState
}: {
  connectors: Connector[];
  report: ProjectReport;
  copyState: CopyState;
}) {
  const runCount = report.runs.reduce((sum, run) => sum + run.count, 0);

  return (
    <>
      <div>
        <p className={styles.muted}>
          Período: de {reportDay(report.periodFrom)} a {reportDay(report.periodTo)}.
        </p>
        <p className={styles.muted} role="status">
          {copyState === 'copied'
            ? 'Relatório copiado.'
            : copyState === 'failed'
              ? 'Não foi possível copiar. Selecione o texto da tela e copie à mão.'
              : ''}
        </p>
      </div>
      <MetricGrid aria-label="Resumo do relatório" density="compact" className={styles.metrics}>
        <MetricItem label="Decisões" value={report.decisions.length} />
        <MetricItem
          label="Mudanças de risco"
          value={report.riskChanges.length}
          tone={report.riskChanges.length > 0 ? 'warning' : 'neutral'}
        />
        <MetricItem label="Execuções" value={runCount} tone={runCount > 0 ? 'info' : 'neutral'} />
      </MetricGrid>
      <ForecastSection forecast={report.forecast} connectors={connectors} />
      <FlowSection metrics={report.metrics} connectors={connectors} />
      <PageSection title="Marcos">
        <MilestonesBody value={report.milestones} />
      </PageSection>
      <RisksSection risks={report.risks} />
      <RiskChangesSection report={report} />
      <DecisionsInPeriod report={report} />
      <RunsInPeriod report={report} />
      <Disclosure summary="De onde vêm estes números">
        <p className={styles.muted}>{report.basis}</p>
      </Disclosure>
    </>
  );
}

function RiskChangesSection({ report }: { report: ProjectReport }) {
  return (
    <PageSection title="Mudanças de risco no período">
      {report.riskChanges.length === 0 ? (
        <EmptyState>Nenhuma mudança de risco registrada no período.</EmptyState>
      ) : (
        <table className={styles.periodTable} aria-label="Mudanças de risco no período">
          <thead>
            <tr>
              <th scope="col">Quando</th>
              <th scope="col">Risco</th>
              <th scope="col">Mudança</th>
            </tr>
          </thead>
          <tbody>
            {report.riskChanges.map((item) => (
              <tr key={`${item.riskId}:${item.change.at}:${item.change.kind}`}>
                <th scope="row">{formatEngineDate(item.change.at)}</th>
                <td className={styles.rowTitle}>{item.title}</td>
                <td>{describeRiskChange(item.change)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </PageSection>
  );
}

function DecisionsInPeriod({ report }: { report: ProjectReport }) {
  return (
    <PageSection title="Decisões do período">
      {report.decisions.length === 0 ? (
        <EmptyState>Nenhuma decisão registrada no período.</EmptyState>
      ) : (
        <table className={styles.periodTable} aria-label="Decisões do período">
          <thead>
            <tr>
              <th scope="col">Quando</th>
              <th scope="col">Título</th>
              <th scope="col">Decisão</th>
            </tr>
          </thead>
          <tbody>
            {report.decisions.map((decision) => (
              <tr key={decision.id}>
                <th scope="row">{formatEngineDate(decision.recordedAt)}</th>
                <td className={styles.rowTitle}>{decision.title}</td>
                <td>{decision.decision}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </PageSection>
  );
}

function RunsInPeriod({ report }: { report: ProjectReport }) {
  return (
    <PageSection title="Execuções do período">
      {report.runs.length === 0 ? (
        <EmptyState
          action={
            <Button type="button" variant="outlined" href={pathTo('runs')}>
              Ver execuções
            </Button>
          }
        >
          Nenhuma execução começou no período.
        </EmptyState>
      ) : (
        <table className={styles.periodTable} aria-label="Execuções do período">
          <thead>
            <tr>
              <th scope="col">Tipo e estado</th>
              <th scope="col">Quantidade</th>
            </tr>
          </thead>
          <tbody>
            {report.runs.map((run) => (
              <tr key={`${run.kind}:${run.state}`}>
                <th scope="row">
                  {runKindLabel(run.kind)} · {runStateLabel(run.state)}
                </th>
                <td>{plural(run.count, 'execução', 'execuções')}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </PageSection>
  );
}
