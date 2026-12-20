import { qaPrefillState, type QaPrefill } from '@/features/qa-handoff';
import { TaskReadinessPanel } from '@/features/task-readiness';
import { useModelConfigured } from '@/features/settings';
import { useAgentLauncher } from '@/features/terminal';
import { AppIcon } from '@/shared/components';
import type { EngineClient } from '@/shared/api';
import { ErrorState, LoadingState, Page, StatusChip, TabStrip } from '@/shared/components/ui';
import { pathTo } from '@/shared/routing';
import { isTerminalState } from '@/shared/schema';
import { runStateLabel } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { Fragment, useState } from 'react';
import { useNavigate } from 'react-router';

import { AgentLedger } from './components/activity/agent-ledger';
import { DetailSection } from './components/activity/detail-section';
import { DetailsTab } from './components/activity/details-tab';
import { DeliveryOutcome } from './components/delivery/delivery-outcome';
import { DeliveryQa } from './components/delivery/delivery-qa';
import { EvidenceTab } from './components/evidence/evidence-tab';
import { ExecutionDetails } from './components/guide/execution-details';
import { RunGuide } from './components/guide/run-guide';
import { HandoffPanels } from './components/handoff/handoff-panels';
import { ImpactDependencies } from './components/impact/impact-dependencies';
import { ResultPanels } from './components/result/result-panels';
import { ExecutionTabPanel, TABS_ID } from './components/tabs/execution-tab-panel';
import { buildEventTimeline } from './domain/event-timeline';
import { deriveExecutionLayout, deriveGlanceCounts } from './domain/execution-layout';
import { returnToExecution } from './domain/execution-return';
import { impactFilePaths, recordedDependencies } from './domain/impact-dependencies';
import { executionStateBadge } from './domain/labels';
import { defaultPullRequestBase } from './domain/pull-request-base';
import { READINESS_ANCHOR } from './domain/execution-anchors';
import { deriveGuide } from './domain/run-guide';
import { pendingApproval } from './domain/run-timeline';
import { deriveEvidence, deriveStages } from './domain/run-workspace';
import { useApproval } from './hooks/use-approval';
import { useExecutionTabs, useHandoffOpen } from './hooks/use-execution-navigation';
import { useExecutionTask } from './hooks/use-execution-task';
import { useGuideActions } from './hooks/use-guide-actions';
import { useRunFollow } from './hooks/use-run-follow';
import { useUndo } from './hooks/use-undo';
import styles from './execution-page.module.scss';

export { workflowSnapshotSchema, type WorkflowSnapshot } from '@/shared/schema';

function BackButton({ label, onClick }: { label: string; onClick: () => void }) {
  return (
    <Button
      type="button"
      variant="outlined"
      color="inherit"
      size="small"
      startIcon={<AppIcon name="back" />}
      onClick={onClick}
    >
      {label}
    </Button>
  );
}

export function ExecutionPage({ runId, client }: { runId: string; client: EngineClient }) {
  const { view, error, setError, refresh, retry } = useRunFollow(client, runId);
  const approval = useApproval(client, runId, view, refresh, setError);
  const { undo, revert } = useUndo(client, runId, view);
  const navigate = useNavigate();
  const modelConfigured = useModelConfigured(client, view !== null && isTerminalState(view.snapshot.state));
  const [handoffOpen, setHandoffOpen] = useHandoffOpen();
  // O cartão "Antes de começar" libera a entrega quando nada essencial falta (ou a pessoa escolhe seguir).
  const [preflightClear, setPreflightClear] = useState(false);
  const [pullRequestOpen, setPullRequestOpen] = useState(false);
  const { tab, setTab, goToSummary } = useExecutionTabs();
  const launcher = useAgentLauncher();
  const work = useExecutionTask(client, runId, view, handoffOpen);
  const { request, branch, taskKey, delivery, agent, handedOff, analysisFinished } = work;

  const pullRequest = delivery?.pullRequests[0] ?? null;
  // O PR que o motor achou pela branch quando o Spock ainda não o sincronizou (ou que o agente informou).
  const agentPullRequest = pullRequest ? null : (agent?.pullRequest ?? null);
  // Quem sai para configurar ou conferir volta a esta execução pela barra de retorno.
  const leaveAndReturn = (to: string) => navigate(to, { state: returnToExecution(runId) });
  const onGuideAction = useGuideActions({
    request,
    handoffOpen,
    onOpenHandoff: () => setHandoffOpen(true),
    onOpenPullRequest: () => setPullRequestOpen(true),
    setTab,
    goToSummary,
    leaveAndReturn,
    search: work.search,
    pullRequest,
    agentPullRequest
  });

  if (error && !view) {
    return (
      <Page
        title="Execução"
        meta="Projetos"
        description="Tente de novo ou volte à lista de execuções."
        actions={<BackButton label="Voltar para Execuções" onClick={() => navigate(pathTo('runs'))} />}
      >
        <ErrorState onRetry={retry}>{error}</ErrorState>
      </Page>
    );
  }
  if (!view) {
    return (
      <Page title="Execução" meta="Projetos" description="Lendo o que o motor registrou desta execução.">
        <LoadingState>Lendo a execução…</LoadingState>
      </Page>
    );
  }

  const { snapshot } = view;
  const result = snapshot.result;
  const stateLabel = runStateLabel(snapshot.state);
  const stateBadge = executionStateBadge(snapshot.state, result?.limitations ?? []);
  const awaitingApproval = snapshot.state === 'awaiting_approval';
  const pending = awaitingApproval ? pendingApproval(view.events) : null;
  const timeline = buildEventTimeline(view.events);
  const stages = deriveStages(view.events, snapshot.state);
  const evidence = deriveEvidence(view.events, result);
  const counts = { stages: stages.length, timeline: timeline.count, evidence: evidence.length };
  const layout = deriveExecutionLayout(snapshot.state, result, counts);
  const guide = deriveGuide({
    events: view.events,
    state: snapshot.state,
    result,
    request,
    pendingActions: pending?.actions.length ?? 0,
    modelConfigured,
    handedOff,
    implemented: work.cycleImplemented,
    delivery,
    agent,
    blockedQuestions: work.readiness.blockingOpen
  });

  const canHandoff = guide.actions.includes('implement') || guide.actions.includes('show-handoff');
  const pullRequestBase = defaultPullRequestBase(work.environment);
  const handoffInput = {
    runId,
    goal: work.goal,
    task: work.task,
    branch,
    summary: result?.summary ?? null,
    impact: result?.impact ?? null,
    harness: work.harness,
    taskContext: work.taskContext,
    taskId: work.taskId
  };
  const workspacePath = work.environment.status === 'ready' ? work.environment.environment.worktreePath : null;
  const openQa = (prefill: QaPrefill) =>
    navigate(pathTo('qualityAssessments'), {
      state: { ...returnToExecution(runId), ...qaPrefillState(prefill) }
    });

  // Uma aba que deixou de existir (a execução mudou de estado) devolve a pessoa ao Resumo em vez de mostrar uma tela vazia.
  const activeTab = layout.tabs.some((item) => item.id === tab) ? tab : 'summary';
  const tabbed = layout.tabs.length > 1;

  const deliveryPanels = (
    <>
      <DeliveryOutcome
        client={client}
        projectId={snapshot.projectId}
        runId={runId}
        branch={branch}
        taskKey={taskKey}
        taskId={work.taskId}
        handedOff={handedOff}
        delivery={delivery}
        pullRequest={pullRequest}
        hasAgentPullRequest={agentPullRequest !== null}
        pullRequestOpen={pullRequestOpen}
        onClosePullRequest={() => setPullRequestOpen(false)}
        searchFailed={work.searchFailed}
        onSearch={work.search}
        pullRequestBase={pullRequestBase}
        cycle={work.cycle}
      />
      {handoffOpen && canHandoff ? (
        <HandoffPanels
          client={client}
          projectId={snapshot.projectId}
          goal={work.goal}
          branch={branch}
          taskKey={taskKey}
          handoffInput={handoffInput}
          environment={work.environment}
          pullRequestBase={pullRequestBase}
          workspacePath={workspacePath}
          harness={work.harness}
          agents={work.agents}
          launcher={launcher}
          preflightClear={preflightClear}
          onPreflightChange={setPreflightClear}
          onRecheckHarness={work.recheckHarness}
          onReloadEnvironment={work.reloadEnvironment}
          onHandedOff={work.onHandedOff}
          leaveAndReturn={leaveAndReturn}
        />
      ) : null}
      {handedOff && analysisFinished ? (
        <DeliveryQa
          client={client}
          projectId={snapshot.projectId}
          branch={branch}
          pullRequest={pullRequest}
          onOpenQa={openQa}
        />
      ) : null}
    </>
  );

  const resultPanels = (
    <ResultPanels
      result={result}
      error={error}
      onRetry={retry}
      affectingLimitations={layout.affectingLimitations}
      impactDependencies={
        <ImpactDependencies
          client={client}
          projectId={snapshot.projectId}
          paths={impactFilePaths(evidence)}
          recorded={recordedDependencies(result?.dependencyGraph)}
        />
      }
      hasEvidenceTab={layout.hasEvidenceTab}
      onOpenEvidence={() => setTab('evidence')}
      glance={deriveGlanceCounts(layout, result, counts)}
      awaitingApproval={awaitingApproval}
      pending={pending}
      approval={approval}
      undo={undo}
      onRevert={() => void revert()}
    />
  );

  // A fase ativa vem primeiro: com a análise pronta e a tarefa a caminho do agente, é a entrega; antes disso, o resultado e a aprovação.
  // As duas ficam numa lista com chave, então trocar de lugar move o bloco sem desmontá-lo (o ambiente e o cartão do agente guardam estado).
  const deliveryFirst = analysisFinished && (handoffOpen || handedOff);
  const panels = deliveryFirst
    ? [
        { key: 'delivery', node: deliveryPanels },
        { key: 'result', node: resultPanels }
      ]
    : [
        { key: 'result', node: resultPanels },
        { key: 'delivery', node: deliveryPanels }
      ];

  return (
    <Page
      title="Execução"
      meta={
        <>
          Projetos · <StatusChip tone={stateBadge.tone}>{stateBadge.label}</StatusChip>
        </>
      }
      width="wide"
      description="Aprovação, entrega e o que esta execução registrou."
      details={<ExecutionDetails />}
      actions={<BackButton label="Todas as execuções" onClick={() => navigate(pathTo('runs'))} />}
    >
      <RunGuide
        guide={guide}
        request={request}
        onAction={onGuideAction}
        busyAction={work.searching ? 'find-pr' : null}
      />
      {tabbed ? (
        <TabStrip
          id={TABS_ID}
          aria-label="Seções da execução"
          tabs={layout.tabs}
          value={activeTab}
          onChange={setTab}
          className={styles.tabs}
        />
      ) : null}

      <ExecutionTabPanel id="summary" active={activeTab === 'summary'} tabbed={tabbed}>
        {analysisFinished && taskKey && work.readiness.wasBlocked ? (
          <section id={READINESS_ANCHOR} tabIndex={-1} className={styles.readiness} aria-label="Tarefa impedida">
            <TaskReadinessPanel
              client={client}
              projectId={snapshot.projectId}
              taskKey={taskKey}
              onChanged={work.readiness.reload}
            />
          </section>
        ) : null}
        {panels.map((item) => (
          <Fragment key={item.key}>{item.node}</Fragment>
        ))}
        {layout.liveLedger ? (
          <DetailSection title={`Etapas (${stages.length})`} defaultOpen>
            <AgentLedger stages={stages} outcome={stateLabel} phase={layout.ledgerPhase} />
          </DetailSection>
        ) : null}
      </ExecutionTabPanel>

      {layout.hasEvidenceTab ? (
        <ExecutionTabPanel id="evidence" active={activeTab === 'evidence'} tabbed={tabbed}>
          <EvidenceTab layout={layout} result={result} evidence={evidence} />
        </ExecutionTabPanel>
      ) : null}

      {layout.hasDetailsTab ? (
        <ExecutionTabPanel id="details" active={activeTab === 'details'} tabbed={tabbed}>
          <DetailsTab
            layout={layout}
            stages={stages}
            stateLabel={stateLabel}
            timeline={timeline}
            usage={result?.usage}
          />
        </ExecutionTabPanel>
      ) : null}
    </Page>
  );
}
