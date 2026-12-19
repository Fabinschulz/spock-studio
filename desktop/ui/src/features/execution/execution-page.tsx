import { AppIcon } from '@/shared/components';
import { usableAgents, useAiToolList } from '@/features/agents';
import { DeliveryDecisionPanel } from '@/features/delivery-decision';
import {
  PipelineTaskSummary,
  handoffRecordedIn,
  implementationDoneIn,
  recordCycleHandoff,
  usePipelineTask
} from '@/features/pipeline-task';
import { PREFLIGHT_FIX_PATH, PreflightCard } from '@/features/preflight';
import { QaHandoffCard, QaOfferCard, qaPrefillState, type QaPrefill } from '@/features/qa-handoff';
import { CreatePullRequestAction } from '@/features/pr-actions';
import { PullRequestPanel } from '@/features/pull-request';
import { useModelConfigured } from '@/features/settings';
import { useAgentLauncher } from '@/features/terminal';
import { openExternalLink, type EngineClient } from '@/shared/api';
import { Disclosure } from '@/shared/components';
import {
  EmptyState,
  ErrorState,
  LoadingState,
  Page,
  PageSection,
  StatusChip,
  TabStrip,
  tabId,
  tabPanelId,
  type TabStripItem
} from '@/shared/components/ui';
import { cyclePath, executionPath, handoffState, pathTo, returnState } from '@/shared/routing';
import { isSucceededRun, isTerminalState, type PreflightPurpose } from '@/shared/schema';
import { markRunHandedOff, recallRunRequest, runStateLabel, wasRunHandedOff } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { Fragment, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { Link, useNavigate } from 'react-router';

import { AgentHandoffCard } from './components/agent-handoff-card';
import { ApproveButton } from './components/approve-button';
import { AgentLedger, type LedgerPhase } from './components/agent-ledger';
import { EventTimeline } from './components/event-timeline';
import { EvidenceList } from './components/evidence-list';
import { ExecutionGlance } from './components/execution-glance';
import { ProposedActions } from './components/proposed-actions';
import { RepositoryPreparation } from './components/repository-preparation';
import {
  ActionOutcomes,
  FailureNotice,
  ImpactSection,
  LimitationsSection,
  UsageSection
} from './components/result-sections';
import { RunGuide } from './components/run-guide';
import { UndoActions } from './components/undo-actions';
import { VerificationSection } from './components/verification-section';
import { branchFor, buildAgentPrompt, searchKey, taskOf } from './domain/agent-handoff';
import { executionDetails } from './domain/execution-details';
import { executionStateBadge } from './domain/labels';
import { defaultPullRequestBase } from './domain/pull-request-base';
import { deriveGuide, weakLimitations, type GuideActionId } from './domain/run-guide';
import { buildEventTimeline } from './domain/event-timeline';
import { pendingApproval } from './domain/run-timeline';
import { deriveEvidence, deriveStages } from './domain/run-workspace';
import { useApproval } from './hooks/use-approval';
import { useProjectHarness } from './hooks/use-project-harness';
import { useTaskContext } from './hooks/use-task-context';
import { useRunFollow } from './hooks/use-run-follow';
import { useTaskAgent } from './hooks/use-task-agent';
import { useTaskDelivery } from './hooks/use-task-delivery';
import { useTaskEnvironment } from './hooks/use-task-environment';
import { useUndo } from './hooks/use-undo';
import styles from './execution-page.module.scss';

export { workflowSnapshotSchema, type WorkflowSnapshot } from '@/shared/schema';

const APPROVAL_ANCHOR = 'aprovacao';
const RESULT_ANCHOR = 'resultado';
const HANDOFF_ANCHOR = 'implementacao';

type ExecutionTab = 'summary' | 'evidence' | 'details';
const TABS_ID = 'execucao';

/** Levar a tarefa ao agente é implementar e entregar o PR: a conferência prévia pede o que as duas coisas exigem. */
const PREFLIGHT_PURPOSES: readonly PreflightPurpose[] = ['implement', 'deliver_pr'];

/** O motor não guarda o texto do pedido; sem a memória deste computador, o agente é avisado de que falta. */
const NO_GOAL = '(o texto do pedido não está guardado neste computador: descreva aqui o que a tarefa pede)';

function goToSection(id: string) {
  const target = document.getElementById(id);
  target?.scrollIntoView?.({ block: 'start' });
  target?.focus({ preventScroll: true });
}

export function ExecutionPage({ runId, client }: { runId: string; client: EngineClient }) {
  const { view, error, setError, refresh, retry } = useRunFollow(client, runId);
  const { busy, chosen, toggle, approve, offersRule, ruleEnabled, alwaysAllow, toggleAlwaysAllow } = useApproval(
    client,
    runId,
    view,
    refresh,
    setError
  );
  const { undo, revert } = useUndo(client, runId, view);
  const navigate = useNavigate();
  const modelConfigured = useModelConfigured(client, view !== null && isTerminalState(view.snapshot.state));
  const [handoffOpen, setHandoffOpen] = useState(false);
  // O cartão "Antes de começar" libera a entrega quando nada essencial falta (ou a pessoa escolhe seguir).
  const [preflightClear, setPreflightClear] = useState(false);
  const [pullRequestOpen, setPullRequestOpen] = useState(false);
  const [handedNow, setHandedNow] = useState<string | null>(null);
  const [tab, setTab] = useState<ExecutionTab>('summary');
  // Os destinos do painel de cima moram no Resumo: quem pede um deles de outra aba troca de aba e só então rola até lá.
  const pendingAnchor = useRef<string | null>(null);
  // Só pergunta quais agentes existem quando a pessoa abre a entrega.
  const agents = usableAgents(useAiToolList(client, handoffOpen));
  const launcher = useAgentLauncher();
  useEffect(() => {
    if (handoffOpen) goToSection(HANDOFF_ANCHOR);
  }, [handoffOpen]);
  useEffect(() => {
    if (tab !== 'summary' || pendingAnchor.current === null) return;
    goToSection(pendingAnchor.current);
    pendingAnchor.current = null;
  }, [tab]);

  const request = recallRunRequest(runId);
  const goal = request?.goal ?? NO_GOAL;
  const task = taskOf(goal, request?.taskType);
  const branch = branchFor(task, runId);
  // O ciclo da tarefa: lido ao abrir, ao voltar à janela e a pedido; o taskId segue no pedido ao agente.
  const cycle = usePipelineTask(client, view?.snapshot.projectId ?? null, searchKey(task), branch);
  // "Levada ao agente": a marca deste computador, ou o registro que o motor guardou no ciclo da tarefa (vale também para execução antiga).
  const handoffRecorded = handoffRecordedIn(cycle.state.status === 'ready' ? cycle.state.result.task : null);
  // A Implementação concluída no ciclo (lida pelo Spock na branch ou declarada pelo agente) também é uma entrega ao agente: a tela
  // não pode seguir oferecendo "Implementar com o agente" para uma tarefa que o ciclo já mostra implementada.
  const cycleImplemented = implementationDoneIn(cycle.state.status === 'ready' ? cycle.state.result.task : null);
  // O agente pode rodar fora do aplicativo (Claude Code, IDE, Cursor, um script): quem sabe é o motor, que lê o git da worktree, o PR da branch e os
  // avisos do agente. Só pergunta depois da análise, e a tela não depende de a pessoa ter clicado em nada.
  const analysisFinished = view !== null && isSucceededRun(view.snapshot.state);
  const { agent } = useTaskAgent(client, view?.snapshot.projectId ?? null, branch, analysisFinished);
  const agentSeen = agent !== null && (agent.status !== 'none' || agent.pullRequest !== null);
  const implemented = cycleImplemented || agent?.status === 'completed' || (agent?.pullRequest ?? null) !== null;
  const handedOff = useMemo(
    () => handedNow === runId || wasRunHandedOff(runId) || handoffRecorded || implemented || agentSeen,
    [handedNow, runId, handoffRecorded, implemented, agentSeen]
  );
  const cycleProjectId = view?.snapshot.projectId ?? null;
  const cycleKey = searchKey(task);
  const onHandedOff = (agent?: string) => {
    markRunHandedOff(runId);
    setHandedNow(runId);
    if (cycleProjectId && cycleKey) void recordCycleHandoff(client, cycleProjectId, cycleKey, agent ?? null);
  };
  const { state: environment, reload: reloadEnvironment } = useTaskEnvironment(
    client,
    view?.snapshot.projectId ?? null,
    branch,
    handoffOpen || handedOff
  );
  const { harness, reload: recheckHarness } = useProjectHarness(client, view?.snapshot.projectId ?? null, handoffOpen);
  const taskContext = useTaskContext(client, view?.snapshot.projectId ?? null, runId, goal, task, handoffOpen);
  const workspacePath = environment.status === 'ready' ? environment.environment.worktreePath : null;
  // O PR só é procurado quando a análise terminou e a tarefa foi levada ao agente (ou quando a pessoa pede).
  const {
    delivery,
    searching,
    failed: searchFailed,
    search
  } = useTaskDelivery(
    client,
    view?.snapshot.projectId ?? null,
    { key: searchKey(task), branch },
    analysisFinished && handedOff
  );

  if (error && !view) {
    return (
      <Page
        title="Execução"
        meta="Operações"
        description="Tente de novo ou volte à lista de execuções."
        actions={
          <Button
            type="button"
            variant="outlined"
            color="inherit"
            size="small"
            startIcon={<AppIcon name="back" size="sm" />}
            onClick={() => navigate(pathTo('runs'))}
          >
            Voltar para Execuções
          </Button>
        }
      >
        <ErrorState onRetry={retry}>{error}</ErrorState>
      </Page>
    );
  }
  if (!view) {
    return (
      <Page title="Execução" meta="Operações" description="Lendo o que o motor registrou desta execução.">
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
  const showEvidence = result !== null || evidence.length > 0;
  const hasActions = pending !== null && pending.actions.length > 0;
  const livePhase =
    snapshot.state === 'awaiting_approval'
      ? ('waiting' as const)
      : snapshot.state === 'running'
        ? ('working' as const)
        : null;
  const guide = deriveGuide({
    events: view.events,
    state: snapshot.state,
    result,
    request,
    pendingActions: pending?.actions.length ?? 0,
    modelConfigured,
    handedOff,
    implemented: cycleImplemented,
    delivery,
    agent
  });

  const pullRequest = delivery?.pullRequests[0] ?? null;
  // O PR que o motor achou pela branch quando o Spock ainda não o sincronizou (ou que o agente informou).
  const agentPullRequest = pullRequest ? null : (agent?.pullRequest ?? null);
  const openQa = (prefill: QaPrefill) =>
    navigate(pathTo('qualityAssessments'), {
      state: {
        ...returnState({ to: 'runs', label: 'a execução', path: executionPath(runId) }),
        ...qaPrefillState(prefill)
      }
    });
  const handoffInput = {
    runId,
    goal,
    task,
    branch,
    summary: result?.summary ?? null,
    impact: result?.impact ?? null,
    harness,
    taskContext,
    taskId: cycle.state.status === 'ready' ? cycle.state.result.task.taskId : null
  };
  const canHandoff = guide.actions.includes('implement') || guide.actions.includes('show-handoff');
  // Quem sai para configurar ou conferir volta a esta execução pela barra de retorno.
  const leaveAndReturn = (to: string) =>
    navigate(to, { state: returnState({ to: 'runs', label: 'a execução', path: executionPath(runId) }) });

  const goToSummary = (anchor: string) => {
    if (tab === 'summary') return goToSection(anchor);
    pendingAnchor.current = anchor;
    setTab('summary');
  };

  const onGuideAction = (action: GuideActionId) => {
    // Tudo o que o painel de cima oferece acontece no Resumo; quem está em outra aba volta para ver o efeito.
    setTab('summary');
    switch (action) {
      case 'implement':
      case 'show-handoff':
        return handoffOpen ? goToSummary(HANDOFF_ANCHOR) : setHandoffOpen(true);
      case 'check-delivery':
        return leaveAndReturn(pathTo('quality'));
      case 'find-pr':
        return void search();
      case 'open-pr':
        return pullRequest || agentPullRequest?.url
          ? void openExternalLink(pullRequest?.url ?? agentPullRequest?.url ?? '')
          : undefined;
      case 'see-pr':
        return setPullRequestOpen(true);
      case 'jump-approval':
        return goToSummary(APPROVAL_ANCHOR);
      case 'see-result':
        return goToSummary(RESULT_ANCHOR);
      case 'configure-model':
        // Configurar um modelo não pode custar o lugar: a barra de retorno leva de volta a esta execução.
        return leaveAndReturn(pathTo('connectionsModels'));
      case 'new-request':
        return navigate(pathTo('engineeringRequest'));
      default:
        // Refazer e tentar de novo levam o texto do pedido, quando ele ainda está à mão: a pessoa não reescreve nada.
        return navigate(pathTo('engineeringRequest'), request ? { state: handoffState(request.goal) } : undefined);
    }
  };
  const evaluation = result?.evaluation;
  const showUsage = Boolean(result?.usage);
  const showLimitations = Boolean(result && result.limitations.length > 0);
  const showVerification = evaluation !== undefined || showLimitations;
  const showObservability = stages.length > 0 || timeline.count > 0 || showEvidence || showVerification || showUsage;
  const ledgerPhase: LedgerPhase =
    livePhase === 'waiting' ? 'waiting' : livePhase === 'working' ? 'working' : stages.length > 0 ? 'done' : 'idle';
  // Enquanto a execução anda, as etapas são o que se acompanha e ficam no Resumo; depois de pronta, viram detalhe técnico.
  const liveLedger = ledgerPhase === 'working' || ledgerPhase === 'waiting';
  const hasEvidenceTab = showEvidence || showVerification;
  const hasDetailsTab = (stages.length > 0 && !liveLedger) || timeline.count > 0 || showUsage;
  const tabs: TabStripItem<ExecutionTab>[] = [
    { id: 'summary', label: 'Resumo' },
    ...(hasEvidenceTab
      ? [
          {
            id: 'evidence' as const,
            label: 'Evidências e avaliação',
            badge: evidence.length > 0 ? evidence.length : undefined
          }
        ]
      : []),
    ...(hasDetailsTab ? [{ id: 'details' as const, label: 'Detalhes técnicos' }] : [])
  ];
  // Uma aba que deixou de existir (a execução mudou de estado) devolve a pessoa ao Resumo em vez de mostrar uma tela vazia.
  const activeTab = tabs.some((item) => item.id === tab) ? tab : 'summary';
  // Os painéis ficam montados e os inativos escondidos: o ambiente da tarefa e o cartão do agente guardam estado.
  const panel = (id: ExecutionTab, children: ReactNode) =>
    tabs.length > 1 ? (
      <div
        role="tabpanel"
        id={tabPanelId(TABS_ID, id)}
        aria-labelledby={tabId(TABS_ID, id)}
        hidden={activeTab !== id}
        className={styles.tabPanel}
      >
        {children}
      </div>
    ) : (
      children
    );

  // A fase ativa vem primeiro: com a análise pronta e a tarefa a caminho do agente, é a entrega; antes disso, o resultado e a aprovação.
  // As duas ficam numa lista com chave, então trocar de lugar move o bloco sem desmontá-lo (o ambiente e o cartão do agente guardam estado).
  const deliveryFirst = analysisFinished && (handoffOpen || handedOff);
  const affectingLimitations = weakLimitations(result?.limitations ?? []).length;

  const deliveryPanels = (
    <>
      {pullRequestOpen && pullRequest ? (
        <PullRequestPanel
          client={client}
          projectId={snapshot.projectId}
          number={String(pullRequest.number)}
          taskKey={searchKey(task)}
          branch={branch}
          taskId={handoffInput.taskId}
          writable
          onClose={() => setPullRequestOpen(false)}
        />
      ) : null}
      {handedOff && !pullRequest && !agentPullRequest ? (
        <CreatePullRequestAction
          client={client}
          projectId={snapshot.projectId}
          taskId={handoffInput.taskId}
          head={branch}
          base={defaultPullRequestBase(environment)}
          onDone={() => void search()}
        />
      ) : null}
      {handedOff && delivery && !pullRequest && delivery.limitations.length > 0 ? (
        <ul className={styles.deliveryNote} aria-label="Por que o PR não apareceu">
          {delivery.limitations.map((limitation) => (
            <li key={limitation}>{limitation}</li>
          ))}
        </ul>
      ) : null}
      {searchFailed ? (
        <ErrorState onRetry={() => void search()}>
          Não consegui procurar o PR agora. O que o Spock já tinha guardado continua valendo.
        </ErrorState>
      ) : null}
      <PipelineTaskSummary state={cycle.state} refreshing={cycle.refreshing} onRefresh={() => void cycle.refresh()} />
      {cycleKey && cycle.state.status === 'ready' ? (
        <p>
          <Link
            to={cyclePath(cycleKey)}
            state={returnState({ to: 'runs', label: 'a execução', path: executionPath(runId) })}
          >
            Ver o ciclo completo desta tarefa
          </Link>
        </p>
      ) : null}
      <DeliveryDecisionPanel
        client={client}
        projectId={snapshot.projectId}
        taskKey={handedOff ? searchKey(task) : null}
      />
      {handoffOpen && canHandoff ? (
        <PreflightCard
          client={client}
          projectId={snapshot.projectId}
          purposes={PREFLIGHT_PURPOSES}
          taskKey={searchKey(task)}
          onProceedChange={setPreflightClear}
          onRechecked={recheckHarness}
          onFix={(target) => leaveAndReturn(PREFLIGHT_FIX_PATH[target])}
        />
      ) : null}
      {handoffOpen && canHandoff && preflightClear ? (
        <RepositoryPreparation
          client={client}
          projectId={snapshot.projectId}
          hint={goal}
          branch={branch}
          briefFor={(path, baseBranch) =>
            buildAgentPrompt({
              ...handoffInput,
              workspacePath: path,
              baseBranch: baseBranch ?? defaultPullRequestBase(environment) ?? null
            })
          }
          environment={environment}
          harness={harness}
          onRecheckHarness={recheckHarness}
          onReady={reloadEnvironment}
        />
      ) : null}
      {handoffOpen && canHandoff && preflightClear ? (
        <AgentHandoffCard
          prompt={buildAgentPrompt({
            ...handoffInput,
            workspacePath,
            baseBranch: defaultPullRequestBase(environment) ?? null
          })}
          branch={branch}
          agents={agents}
          environment={environment}
          onOpenAgent={
            launcher
              ? (agentId) => {
                  launcher.launch({ projectId: snapshot.projectId, branch, agentId });
                  // Abrir o agente com o pedido é levar a tarefa a ele: o PR passa a ser procurado, como ao copiar o pedido.
                  onHandedOff(agentId);
                }
              : undefined
          }
          onHandedOff={onHandedOff}
          onConnectAgent={() => leaveAndReturn(pathTo('agentsIde'))}
          harness={harness}
          onConfigureHarness={() => leaveAndReturn(pathTo('projectHarness'))}
          onCheckDelivery={() => leaveAndReturn(pathTo('quality'))}
        />
      ) : null}
      {handedOff && analysisFinished ? (
        // Com o PR aberto, a passagem para o QA vira uma oferta que depende do perfil de uso; sem PR, segue o cartão do detalhe.
        pullRequest ? (
          <QaOfferCard
            client={client}
            projectId={snapshot.projectId}
            branch={branch}
            pullRequest={pullRequest}
            onOpenQa={openQa}
          />
        ) : (
          <QaHandoffCard client={client} projectId={snapshot.projectId} branch={branch} onOpenQa={openQa} />
        )
      ) : null}
    </>
  );

  const resultPanels = (
    <>
      {result?.summary ? <p>{result.summary}</p> : null}
      {affectingLimitations > 0 && hasEvidenceTab ? (
        <p className={styles.limitationsPointer}>
          {affectingLimitations === 1
            ? '1 limitação afeta o resultado.'
            : `${affectingLimitations} limitações afetam o resultado.`}{' '}
          <Button type="button" variant="text" size="small" onClick={() => setTab('evidence')}>
            Ver em Evidências e avaliação
          </Button>
        </p>
      ) : null}
      {error ? <ErrorState onRetry={retry}>{error}</ErrorState> : null}

      {showObservability ? (
        <ExecutionGlance
          counts={{
            stages: stages.length,
            timeline: timeline.count,
            evidence: evidence.length,
            modelCalls: result?.usage ? result.usage.modelCalls : null,
            tokens: result?.usage ? result.usage.inputTokens + result.usage.outputTokens : null
          }}
        />
      ) : null}

      {result?.error ? <FailureNotice error={result.error} /> : null}

      {result?.impact ? (
        <div id={RESULT_ANCHOR} tabIndex={-1} className={styles.anchor}>
          <ImpactSection impact={result.impact} />
        </div>
      ) : null}

      {awaitingApproval ? <span id={APPROVAL_ANCHOR} tabIndex={-1} className={styles.anchor} /> : null}
      {pending && hasActions ? (
        <ProposedActions
          pending={pending}
          chosen={chosen}
          busy={busy}
          onToggle={toggle}
          alwaysAllow={
            offersRule ? { enabled: ruleEnabled, checked: alwaysAllow, onToggle: toggleAlwaysAllow } : undefined
          }
        />
      ) : null}
      {result?.actions && result.actions.length > 0 ? <ActionOutcomes actions={result.actions} /> : null}
      <UndoActions undo={undo} onRevert={() => void revert()} />

      {awaitingApproval ? (
        <ApproveButton
          busy={busy}
          hasActions={hasActions}
          chosenCount={chosen.length}
          alwaysAllow={alwaysAllow}
          onApprove={() => void approve()}
        />
      ) : null}
    </>
  );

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
          Operações · <StatusChip tone={stateBadge.tone}>{stateBadge.label}</StatusChip>
        </>
      }
      width="wide"
      description="Aprovação, entrega e o que esta execução registrou."
      details={executionDetails()}
      actions={
        <Button
          type="button"
          variant="outlined"
          color="inherit"
          size="small"
          startIcon={<AppIcon name="back" size="sm" />}
          onClick={() => navigate(pathTo('runs'))}
        >
          Todas as execuções
        </Button>
      }
    >
      <RunGuide guide={guide} request={request} onAction={onGuideAction} busyAction={searching ? 'find-pr' : null} />
      {tabs.length > 1 ? (
        <TabStrip
          id={TABS_ID}
          aria-label="Seções da execução"
          tabs={tabs}
          value={activeTab}
          onChange={setTab}
          className={styles.tabs}
        />
      ) : null}

      {panel(
        'summary',
        <>
          {panels.map((item) => (
            <Fragment key={item.key}>{item.node}</Fragment>
          ))}
          {liveLedger ? (
            <DetailSection title={`Etapas (${stages.length})`} defaultOpen>
              <AgentLedger stages={stages} outcome={stateLabel} phase={ledgerPhase} />
            </DetailSection>
          ) : null}
        </>
      )}

      {hasEvidenceTab
        ? panel(
            'evidence',
            <>
              {showEvidence ? (
                <PageSection title={`Evidências (${evidence.length})`}>
                  {evidence.length > 0 ? (
                    <>
                      {result === null ? <p>O texto de cada trecho aparece quando a execução termina.</p> : null}
                      <EvidenceList items={evidence} />
                    </>
                  ) : (
                    <EmptyState>Nenhuma evidência nesta execução.</EmptyState>
                  )}
                </PageSection>
              ) : null}
              {showVerification ? (
                <PageSection title="Como isto foi verificado">
                  <VerificationSection evaluation={evaluation} limitations={result?.limitations ?? []} />
                  {showLimitations ? (
                    <>
                      <h3 className={styles.limitationsTitle}>Limitações ({result!.limitations.length})</h3>
                      <LimitationsSection limitations={result!.limitations} />
                    </>
                  ) : null}
                </PageSection>
              ) : null}
            </>
          )
        : null}

      {hasDetailsTab
        ? panel(
            'details',
            <>
              {stages.length > 0 && !liveLedger ? (
                <PageSection title={`Etapas (${stages.length})`}>
                  <AgentLedger stages={stages} outcome={stateLabel} phase={ledgerPhase} />
                </PageSection>
              ) : null}
              {timeline.count > 0 ? (
                <PageSection title={`O que aconteceu (${timeline.count})`}>
                  <EventTimeline timeline={timeline} />
                </PageSection>
              ) : null}
              {showUsage ? (
                <PageSection title="Uso do modelo">
                  <UsageSection usage={result!.usage!} />
                </PageSection>
              ) : null}
            </>
          )
        : null}
    </Page>
  );
}

/** O que a pessoa consulta quando quer: recolhido, com o número no título, e aberto só onde há o que decidir ou o que está acontecendo. */
function DetailSection({
  title,
  defaultOpen = false,
  children
}: {
  title: string;
  defaultOpen?: boolean;
  children: ReactNode;
}) {
  return (
    <Disclosure summary={title} defaultOpen={defaultOpen} className={styles.detailSection}>
      {children}
    </Disclosure>
  );
}
