import { AiWaysCard, hasAiWay, useAiToolList, usableAgents } from '@/features/agents';
import { useConnectionsAttention } from '@/features/connections-hub';
import { countOpenActivity, useActivityFeed, type ActivityCounts, type ActivityFeed } from '@/features/runs';
import { AttachmentInsightsPanel } from '@/features/attachment-insights';
import {
  RequestComposer,
  type AskKind,
  type ComposerPrefill,
  type ComposerRequest,
  type ComposerShortcut
} from '@/features/ask';
import {
  BootContextPanel,
  BootProgressList,
  BootResultCard,
  createBootApi,
  asksForMine,
  offersOpenItems,
  OpenItemsPicker,
  RecentBoots,
  taskGoal,
  toolsAskForMine,
  useBoot
} from '@/features/boot';
import {
  awaitingFromRecord,
  resumesByItself,
  useConversation,
  type AwaitingRequest
} from '@/features/conversation-state';
import {
  ConversationTurnDetails,
  ConversationTurnProgress,
  createConversationApi,
  useConversationTurn
} from '@/features/conversation-turn';
import { ErrorReportingNotice } from '@/features/error-reporting';
import { RecentProjectsList, useProjectSelectionContext } from '@/features/project-selection';
import { ConversationTimeline, createWorkspaceSessionApi, useWorkspaceSession } from '@/features/workspace-session';
import { isTauriRuntime, type EngineClient } from '@/shared/api';
import type { BootRecord } from '@/shared/schema';
import { handoffState, pathTo, paths, returnState } from '@/shared/routing';
import { Disclosure, InlineNotice, UndoFeedback } from '@/shared/components';
import { useEngineStatus, useUndoFeedback } from '@/shared/hooks';
import { useValueStore } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useEffect, useMemo, useRef, useState, type Dispatch, type SetStateAction } from 'react';
import { useNavigate } from 'react-router';

import { ApprovalQueue } from './approval-queue';
import { AwaitingNotice, useAwaitingResume } from './awaiting-request';
import { HomeHeader, type HomeWorkspaceFacts } from './home-header';
import { HomeHistory } from './home-history';
import styles from './home-page.module.scss';
import { HomeStatus } from './home-status';
import { IntelligencePostureStrip } from './intelligence-posture';
import { HomeOverview } from './overview';
import { ProjectResources } from './project-resources';
import { StopRequest } from './stop-request';
import { QuickStarts, TASKS_QUERY, type QuickStart } from './quick-starts';
import {
  countDone,
  NextStepCard,
  nextSetupStep,
  SETUP_STEPS,
  setSetupGuideVisible,
  SetupChecklist,
  useSetupGuidePreference,
  useSetupStatus
} from './setup-checklist';

// O tipo de atividade que a pessoa marcou de propósito vira a capacidade do Spock direto, sem interpretar o texto.
const CAPABILITY_BY_KIND: Record<AskKind, string> = {
  request: 'engineering.request',
  agent: 'engineering.code_question',
  assistant: 'management.assistant',
  idea: 'ideas.idea_to_project'
};
interface HomePageProps {
  client: EngineClient;
  findShortcuts?: (text: string) => readonly ComposerShortcut[];
}

function HomeActivityReader({
  client,
  setFeed,
  setCounts
}: {
  client: EngineClient;
  setFeed: Dispatch<SetStateAction<ActivityFeed | null>>;
  setCounts: Dispatch<SetStateAction<ActivityCounts | null>>;
}) {
  const feedState = useActivityFeed(client);
  useEffect(() => {
    if (feedState.status === 'ready') {
      setFeed(feedState.value);
      setCounts(countOpenActivity(feedState.value.tasks));
    } else if (feedState.status === 'error') {
      setFeed(null);
      setCounts(null);
    }
  }, [feedState, setCounts, setFeed]);
  return null;
}

export function HomePage({ client, findShortcuts }: HomePageProps) {
  const navigate = useNavigate();
  const { selected, recents, pick, error } = useProjectSelectionContext();
  const engine = useEngineStatus();
  const engineReady = isTauriRuntime() && engine.status === 'ready';
  const setup = useSetupStatus(client, selected?.projectId ?? null, engineReady);
  const aiTools = useAiToolList(client, engineReady);
  const agentInstalled = aiTools ? aiTools.some((tool) => tool.installed) : null;
  const setupGuide = useSetupGuidePreference();
  const bootApi = useMemo(() => (engineReady ? createBootApi(client) : null), [client, engineReady]);
  // A conversa do projeto vive acima das rotas: o pedido, o que a pessoa marcou e o que ela escreveu sobrevivem à ida à configuração.
  const conversation = useConversation(selected?.projectId ?? null);
  const boot = useBoot(bootApi, conversation.bootSessions);
  const conversationApi = useMemo(() => (engineReady ? createConversationApi(client) : null), [client, engineReady]);
  const turn = useConversationTurn(conversationApi);
  // Um pedido por vez, seja ele turno de conversa ou Boot: os dois escrevem na mesma conversa.
  const bootRunning = boot.state.status === 'running' || turn.state.status === 'running';
  const awaiting = useValueStore(conversation.awaiting);
  const sessionApi = useMemo(() => (engineReady ? createWorkspaceSessionApi(client) : null), [client, engineReady]);
  const session = useWorkspaceSession(sessionApi, selected?.projectId ?? null);
  const lastProject = useRef<string | null>(null);
  const [prefill, setPrefill] = useState<ComposerPrefill | null>(null);
  // A lista completa só abre sob pedido: o cartão do próximo passo já basta na maioria das visitas.
  const [checklistOpen, setChecklistOpen] = useState(false);
  // Um aviso só para as listas da tela: tirar um item de qualquer uma delas fala por aqui e oferece o "Desfazer".
  const feedback = useUndoFeedback();

  // O atalho só preenche a entrada: enviar continua sendo uma ação da pessoa, na própria entrada.
  const fillQuickStart = (start: QuickStart) => {
    if (start.text === undefined || start.kind === undefined) return;
    const { text, kind } = start;
    setPrefill((previous) => ({ nonce: (previous?.nonce ?? 0) + 1, text, kind }));
  };

  const [activityFeed, setActivityFeed] = useState<ActivityFeed | null>(null);
  const [activityCounts, setActivityCounts] = useState<ActivityCounts | null>(null);
  const connectionsAttention = useConnectionsAttention(client, engineReady && Boolean(selected));

  // Boots que recuperam outro: chip "Retomada" na timeline (sem persistir no contrato da sessão).
  const [recoveries, setRecoveries] = useState<Record<string, string>>({});
  const [recoveriesProjectId, setRecoveriesProjectId] = useState(selected?.projectId);
  if (selected?.projectId !== recoveriesProjectId) {
    setRecoveriesProjectId(selected?.projectId);
    setRecoveries({});
    setActivityFeed(null);
    setActivityCounts(null);
  }

  const rememberTurn = async (
    projectId: string | undefined,
    text: string,
    record: BootRecord,
    attachments?: ComposerRequest['attachments'],
    options: { resumed?: boolean } = {}
  ) => {
    if (!projectId) return;
    // Um pedido que parou por falta de conexão fica esperando; qualquer outro resultado encerra a espera.
    // A espera pertence ao projeto do pedido, que pode ainda não ser o aberto quando o resultado chega.
    conversation.of(projectId).awaiting.set(awaitingFromRecord(record, text));
    if (record.recoversBootId) {
      const recovered = record.recoversBootId;
      setRecoveries((prev) => (prev[record.id] === recovered ? prev : { ...prev, [record.id]: recovered }));
    }
    // Ao retomar, a pergunta já está na conversa: só a resposta nova entra.
    await session.append([
      ...(options.resumed
        ? []
        : [
            {
              role: 'user' as const,
              text,
              ...(attachments && attachments.length > 0 ? { attachments } : {})
            }
          ]),
      { role: 'assistant', text: record.result?.headline ?? null, bootId: record.id }
    ]);
  };

  const prepareRequest = async (request: ComposerRequest) => {
    // Já há um pedido em preparo: este é descartado, e a tela não navega no lugar do primeiro.
    if (boot.isRunning() || turn.isRunning()) return true;
    lastProject.current = request.projectId;
    // Com modelo e projeto, texto livre vira conversa (ADR-0020). O tipo marcado e os anexos seguem pelo Boot, que sabe abrir
    // a tela certa; sem modelo, ou se o turno falhar, o Boot responde do jeito de sempre.
    const conversational =
      Boolean(request.projectId) &&
      setup.model === true &&
      !request.explicit &&
      !(request.attachments && request.attachments.length > 0);
    if (conversational && request.projectId) {
      boot.dismiss();
      if (await turn.ask(request.projectId, request.text)) {
        await session.refresh(request.projectId);
        return true;
      }
    } else {
      turn.reset();
    }
    // Sem tipo marcado, o Boot interpreta só o texto (Universal Intelligence). Hint/capacidade só quando a pessoa escolheu.
    const record = await boot.request({
      projectId: request.projectId,
      text: request.text,
      ...(request.explicit ? { capabilityId: CAPABILITY_BY_KIND[request.kind] } : {}),
      ...(request.attachments && request.attachments.length > 0 ? { attachments: request.attachments } : {})
    });
    if (record) await rememberTurn(request.projectId, request.text, record, request.attachments);
    return record !== null;
  };

  // O Boot antigo volta ao mesmo cartão do pedido novo; `null` quando já há um em preparo ou o motor não respondeu.
  const resumeBoot = async (bootId: string) => {
    if (!selected || boot.isRunning() || turn.isRunning()) return null;
    turn.reset();
    lastProject.current = selected.projectId;
    const record = await boot.resume(selected.projectId, bootId);
    if (record) await rememberTurn(selected.projectId, record.request ?? '', record);
    return record;
  };

  const openBoot = async (bootId: string) => {
    if (!selected || boot.isRunning() || turn.isRunning()) return null;
    turn.reset();
    lastProject.current = selected.projectId;
    return boot.open(selected.projectId, bootId);
  };

  const chooseCapability = (capabilityId: string) => {
    if (boot.state.status !== 'ready' || turn.isRunning()) return;
    const text = boot.state.text;
    const projectId = lastProject.current ?? selected?.projectId ?? undefined;
    void (async () => {
      const record = await boot.request({ projectId, text, capabilityId });
      if (record) await rememberTurn(projectId, text, record);
    })();
  };

  // Consulta direta no projeto aberto (ex.: listar tarefas), sem AskKind.
  const runProjectShortcut = (shortcut: { text: string; capabilityId?: string }) => {
    if (!selected || boot.isRunning() || turn.isRunning()) return;
    turn.reset();
    lastProject.current = selected.projectId;
    void (async () => {
      const record = await boot.request({
        projectId: selected.projectId,
        text: shortcut.text,
        ...(shortcut.capabilityId ? { capabilityId: shortcut.capabilityId } : {})
      });
      if (record) await rememberTurn(selected.projectId, shortcut.text, record);
    })();
  };

  // A conexão que faltava existe: o pedido volta a rodar como a pessoa o escreveu, e a conversa continua de onde parou.
  const resumeAwaiting = (request: AwaitingRequest) => {
    if (!selected || boot.isRunning() || turn.isRunning()) return;
    turn.reset();
    conversation.awaiting.set(null);
    lastProject.current = selected.projectId;
    void (async () => {
      const record = await boot.request({
        projectId: selected.projectId,
        text: request.text,
        capabilityId: request.capabilityId
      });
      if (record) await rememberTurn(selected.projectId, request.text, record, undefined, { resumed: true });
    })();
  };
  const awaitingResume = useAwaitingResume({
    api: bootApi,
    projectId: selected?.projectId ?? null,
    awaiting,
    busy: bootRunning,
    auto: awaiting ? resumesByItself(awaiting) : false,
    onReady: resumeAwaiting
  });

  // Fechar o resultado também desiste da espera: a pessoa não quer mais aquele pedido.
  const dismissResult = () => {
    boot.dismiss();
    conversation.awaiting.set(null);
  };

  const pickAndConfigure = async () => {
    if (await pick()) navigate(SETUP_STEPS[0]!.to);
  };

  const dismissSetup = () => {
    setChecklistOpen(false);
    setSetupGuideVisible(false);
  };

  const showSetup = () => {
    setChecklistOpen(true);
    setSetupGuideVisible(true);
  };

  // O passo da IA vale por qualquer das duas vias; o aviso do compositor segue olhando só a chave (`setup.model`),
  // porque o assistente de gestão ainda precisa de provedor.
  const guide = { ...setup, model: hasAiWay(setup.model, usableAgents(aiTools)) };
  const setupPending = countDone(guide) < SETUP_STEPS.length;
  // Quem pediu o guia (pelo botão Ajuda, por exemplo) o vê mesmo com tudo feito; sem escolha, ele só aparece enquanto falta passo.
  const setupVisible = setupGuide === 'shown' || (setupGuide !== 'hidden' && setupPending);
  const nextStep = setupVisible ? nextSetupStep(guide) : null;
  // Lista completa: sob pedido explícito, ou quando a pessoa pediu o guia pelo Ajuda.
  const showFullChecklist = setupVisible && (checklistOpen || setupGuide === 'shown');

  const blockingSetup = Boolean(nextStep && !nextStep.optional && !showFullChecklist);
  const optionalSetup = Boolean(nextStep && nextStep.optional && !showFullChecklist);
  const postureFacts: HomeWorkspaceFacts | null = engineReady
    ? {
        harness: setup.prepare,
        model: setup.model,
        agent: agentInstalled,
        connections: setup.tools,
        ...(selected
          ? { awaitingApproval: activityCounts?.waiting ?? null, running: activityCounts?.running ?? null }
          : {})
      }
    : null;
  const setupProgress =
    setupVisible && setupPending
      ? {
          done: countDone(guide),
          total: SETUP_STEPS.length,
          ...(nextStep?.id === 'project'
            ? { onPickProject: () => void pickAndConfigure() }
            : { to: nextStep?.to ?? paths.configure })
        }
      : null;
  const setupCard =
    nextStep && !showFullChecklist ? (
      nextStep.id === 'model' ? (
        <AiWaysCard
          modelConfigured={setup.model}
          tools={aiTools}
          keyTo={paths.connectionsModels}
          agentTo={paths.agentsIde}
          footer={
            <>
              <Button variant="text" color="inherit" size="small" onClick={() => setChecklistOpen(true)}>
                Ver todos os primeiros passos
              </Button>
              <Button variant="text" color="inherit" size="small" onClick={dismissSetup}>
                Ocultar
              </Button>
            </>
          }
        />
      ) : (
        <NextStepCard
          step={nextStep}
          onPickProject={() => void pickAndConfigure()}
          onDismiss={dismissSetup}
          onShowAll={() => setChecklistOpen(true)}
        />
      )
    ) : null;

  const [historyOpen, setHistoryOpen] = useState(false);
  const conversationStarted =
    session.messages.length > 0 || boot.state.status !== 'idle' || turn.state.status !== 'idle';
  const lastRequestText = [...session.messages].reverse().find((message) => message.role === 'user')?.text ?? null;

  // O passo seguinte do guia continua à vista: é a ação que falta, e some quando tudo está pronto.
  const setupExtras = (
    <>
      {optionalSetup ? setupCard : null}
      {setupPending && setupGuide === 'hidden' ? (
        <p className={styles.restore}>
          <Button variant="text" color="inherit" size="small" onClick={showSetup}>
            Mostrar os primeiros passos
          </Button>
        </p>
      ) : null}
    </>
  );

  // O progresso e o resultado aparecem na conversa, atrás do painel: ele fecha ao pedir, e a pessoa vê o que acontece.
  const resumeFromHistory = (bootId: string) => {
    setHistoryOpen(false);
    return resumeBoot(bootId);
  };
  const openFromHistory = (bootId: string) => {
    setHistoryOpen(false);
    return openBoot(bootId);
  };

  const history = (
    <HomeOverview
      client={client}
      engineReady={engineReady}
      activityFeed={engineReady ? activityFeed : undefined}
      recentProjects={selected ? 0 : recents.length}
      onRemoved={feedback.announce}
      projects={selected ? null : <RecentProjectsList onRemoved={feedback.announce} />}
      requests={
        bootApi && selected ? (
          <RecentBoots
            api={bootApi}
            projectId={selected.projectId}
            busy={bootRunning}
            refreshKey={boot.state.status === 'ready' ? boot.state.record.id : null}
            onResume={resumeFromHistory}
            onOpen={openFromHistory}
            onRemoved={feedback.announce}
          />
        ) : null
      }
    />
  );

  // O resultado do pedido que está à vista é a vez atual do Spock na conversa, no fim dela. Fica sempre no mesmo lugar, antes e
  // depois de a sessão guardar a mensagem, para a lista de tarefas dentro dele não ser remontada nem recarregada.
  const readyBootId = boot.state.status === 'ready' ? boot.state.record.id : null;
  const outcome =
    boot.state.status === 'ready' ? (
      <div className={styles.bootOutcome}>
        <BootResultCard
          record={boot.state.record}
          brief={boot.state.brief}
          onOpen={(route) => {
            const ready = boot.state.status === 'ready' ? boot.state : null;
            const label = ready?.record.result?.routeLabel ?? 'Abrir';
            const bootId = ready?.record.id;
            if (bootId) void session.appendCrumbs([{ route, label, bootId }]);
            // Quem sai para ligar a conexão que faltava ganha o caminho de volta para a conversa.
            const waiting = ready ? awaitingFromRecord(ready.record, ready.text) !== null : false;
            navigate(route, {
              state: {
                ...handoffState(ready?.text ?? ''),
                ...(waiting ? returnState({ to: 'home', label: 'a conversa' }) : {})
              }
            });
          }}
          onChoose={chooseCapability}
          onDismiss={dismissResult}
        >
          {bootApi && selected && offersOpenItems(boot.state.record) ? (
            <OpenItemsPicker
              key={selected.projectId}
              api={bootApi}
              projectId={selected.projectId}
              onPick={(item) =>
                navigate(pathTo('engineeringRequest'), { state: handoffState(taskGoal(item), item.type) })
              }
              onRemoved={feedback.announce}
              selectionMemory={conversation.selection}
              viewMemory={conversation.taskView}
              initialMine={asksForMine(boot.state.record)}
              renderPreviewExtras={(item) => (
                <AttachmentInsightsPanel
                  client={client}
                  projectId={selected.projectId}
                  taskKey={item.key}
                  source={item.source}
                />
              )}
            />
          ) : null}
        </BootResultCard>
        {boot.state.record.result ? (
          <Disclosure summary="Ver como o Spock chegou nisso">
            <BootContextPanel result={boot.state.record.result} brief={boot.state.brief} />
          </Disclosure>
        ) : null}
      </div>
    ) : null;
  // O que a pessoa pediu fica na conversa desde o envio até a sessão guardar a mensagem dela, sem piscar entre o andamento e o resultado.
  // Uma retomada já tem o pedido guardado: só a resposta nova entra.
  const pendingRequest =
    turn.state.status === 'running' || turn.state.status === 'cancelled'
      ? turn.state.text
      : turn.state.status === 'answered' && turn.state.text !== lastRequestText
        ? turn.state.text
        : boot.state.status === 'running'
          ? (boot.state.text ?? null)
          : boot.state.status === 'ready' &&
              boot.state.text &&
              boot.state.text !== lastRequestText &&
              !session.messages.some((message) => message.bootId === readyBootId)
            ? boot.state.text
            : null;
  // A resposta do turno já está na conversa (o motor gravou); aqui fica só o que a explica, e a lista de tarefas quando o
  // modelo as leu: o quadro sincroniza as fontes, que o turno sozinho não pode fazer.
  const turnOutcome =
    turn.state.status === 'answered' ? (
      <div className={styles.bootOutcome}>
        {bootApi &&
        selected &&
        turn.state.turn.tools.some(
          (tool) => tool.capabilityId === 'management.open_items' && tool.status === 'completed'
        ) ? (
          <OpenItemsPicker
            key={selected.projectId}
            api={bootApi}
            projectId={selected.projectId}
            onPick={(item) =>
              navigate(pathTo('engineeringRequest'), { state: handoffState(taskGoal(item), item.type) })
            }
            onRemoved={feedback.announce}
            selectionMemory={conversation.selection}
            viewMemory={conversation.taskView}
            initialMine={toolsAskForMine(turn.state.turn.tools)}
          />
        ) : null}
        <Disclosure summary="Ver como o Spock chegou nisso">
          <ConversationTurnDetails turn={turn.state.turn} />
        </Disclosure>
      </div>
    ) : null;
  const fellBack =
    turn.state.status === 'fell-back' ? (
      <InlineNotice tone="info">
        O modelo não respondeu{turn.state.errorCode ? ` (${turn.state.errorCode})` : ''}; respondi sem ele, pelo Spock.
      </InlineNotice>
    ) : null;
  const trailing =
    turn.state.status === 'running' ? (
      <StopRequest onStop={turn.cancel}>
        <ConversationTurnProgress stage={turn.state.stage} tools={turn.state.tools} preview={turn.state.preview} />
      </StopRequest>
    ) : turn.state.status === 'cancelled' ? (
      <InlineNotice tone="info">
        Você parou o pedido antes da resposta. Nada dele ficou guardado na conversa.
      </InlineNotice>
    ) : boot.state.status === 'running' ? (
      <StopRequest onStop={boot.cancel}>
        <BootProgressList label={boot.state.label} progress={boot.state.progress} />
      </StopRequest>
    ) : boot.state.status === 'failed' ? (
      <InlineNotice tone="danger">
        <p>{boot.state.message}</p>
        <p>
          Tente de novo; se continuar, veja o{' '}
          <Button type="button" variant="text" size="small" href={pathTo('settingsDiagnostics')}>
            Diagnóstico
          </Button>
          .
        </p>
      </InlineNotice>
    ) : outcome ? (
      <>
        {fellBack}
        {outcome}
      </>
    ) : (
      turnOutcome
    );

  const headerActions = (
    <>
      {postureFacts ? (
        <HomeStatus facts={postureFacts} projectOpen={Boolean(selected)} connectionsAttention={connectionsAttention}>
          <IntelligencePostureStrip
            facts={postureFacts}
            projectOpen={Boolean(selected)}
            connectionsAttention={connectionsAttention}
            setupProgress={setupProgress}
          />
        </HomeStatus>
      ) : null}
      {selected ? (
        <HomeHistory open={historyOpen} onOpen={() => setHistoryOpen(true)} onClose={() => setHistoryOpen(false)}>
          {history}
        </HomeHistory>
      ) : (
        <Button variant="outlined" size="small" onClick={() => void pickAndConfigure()}>
          Abrir projeto
        </Button>
      )}
    </>
  );

  return (
    <div className={styles.page}>
      <div className={styles.canvas}>
        <HomeHeader projectName={selected?.displayName ?? null} actions={headerActions} />
        {engineReady ? (
          <HomeActivityReader client={client} setFeed={setActivityFeed} setCounts={setActivityCounts} />
        ) : null}
        {activityFeed && selected ? <ApprovalQueue tasks={activityFeed.tasks} /> : null}
        {blockingSetup ? setupCard : null}
        <ErrorReportingNotice />
        {error ? (
          <InlineNotice tone="danger" title="Não foi possível abrir o projeto">
            {error}
          </InlineNotice>
        ) : null}

        <div className={styles.composer}>
          <ConversationTimeline
            messages={session.messages}
            crumbs={session.crumbs}
            recoveries={recoveries}
            loading={session.state.status === 'loading'}
            busy={bootRunning}
            onOpenBoot={(bootId) => void openBoot(bootId)}
            onOpenCrumb={(route) => navigate(route)}
            resultBootId={readyBootId}
            pendingRequest={pendingRequest}
            trailing={trailing}
          />
          <RequestComposer
            prefill={prefill}
            findShortcuts={findShortcuts}
            onRequest={boot.available ? prepareRequest : undefined}
            lastRequestText={lastRequestText}
            busy={bootRunning}
            readiness={{ modelConfigured: setup.model, agentInstalled }}
            initialText={conversation.draft.get()}
            onTextChange={conversation.draft.set}
            suggestions={
              selected && !conversationStarted ? (
                <QuickStarts onFill={fillQuickStart} onRun={runProjectShortcut} busy={bootRunning} />
              ) : null
            }
          />
          {awaiting ? (
            <AwaitingNotice
              request={awaiting}
              auto={resumesByItself(awaiting)}
              busy={bootRunning}
              onTryNow={awaitingResume.checkNow}
              onCancel={() => conversation.awaiting.set(null)}
            />
          ) : null}
        </div>

        {showFullChecklist ? (
          <SetupChecklist status={guide} onPickProject={() => void pickAndConfigure()} onDismiss={dismissSetup} />
        ) : null}
        {setupExtras}

        {selected ? (
          <ProjectResources
            onTasks={() => runProjectShortcut(TASKS_QUERY)}
            onActivity={() => setHistoryOpen(true)}
            busy={bootRunning}
          />
        ) : (
          history
        )}
      </div>
      <UndoFeedback feedback={feedback} />
    </div>
  );
}
