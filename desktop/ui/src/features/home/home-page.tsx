import { useAiToolList } from '@/features/agents';
import { RequestComposer, type ComposerPrefill, type ComposerShortcut } from '@/features/ask';
import { createBootApi, useBoot } from '@/features/boot';
import { useConnectionsAttention } from '@/features/connections-hub';
import { useConversation } from '@/features/conversation-state';
import { createConversationApi, useConversationTurn } from '@/features/conversation-turn';
import { ErrorReportingNotice } from '@/features/error-reporting';
import { useProjectSelectionContext } from '@/features/project-selection';
import { ConversationTimeline, createWorkspaceSessionApi } from '@/features/workspace-session';
import { isTauriRuntime, type EngineClient } from '@/shared/api';
import { InlineNotice, UndoFeedback } from '@/shared/components';
import { useEngineStatus, useUndoFeedback } from '@/shared/hooks';
import { useValueStore } from '@/shared/utils';
import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router';

import { HomeActivityReader, useHomeActivity } from './hooks/use-home-activity';
import { ConversationAwaiting } from './components/awaiting-request/conversation-awaiting';
import { ComposerNotices } from './components/composer-notices/composer-notices';
import { useConversationViewport } from './hooks/use-conversation-viewport';
import { useOpenConversation } from './hooks/use-open-conversation';
import { ConversationCycle } from './components/cycle-resume/conversation-cycle';
import { useHomeCycle } from './hooks/use-home-cycle';
import { ConversationWelcome, HomeHeader } from './components/home-header/home-header';
import { HomeHeaderActions } from './components/home-header/home-header-actions';
import styles from './home-page.module.scss';
import { HomeHistoryPanel } from './components/overview/home-history-panel';
import { ConnectedProjectSelector } from './components/project-selector/connected-project-selector';
import { postureFactsOf } from './domain/posture-facts';
import { QuickStarts, type QuickStart } from './components/quick-starts/quick-starts';
import { useEnvironmentWait } from './hooks/use-environment-wait';
import { useIncomingRequest } from './hooks/use-incoming-request';
import { useRecoveries } from './hooks/use-recoveries';
import { useRequestFlow } from './hooks/use-request-flow';
import { useSetupStatus } from './hooks/use-setup-status';
import { ConversationTrailing } from './components/spoken-turn/conversation-trailing';
import { MessageReads } from './components/spoken-turn/message-reads';
import { useSpokenTurn } from './hooks/use-spoken-turn';

interface HomePageProps {
  client: EngineClient;
  findShortcuts?: (text: string) => readonly ComposerShortcut[];
}

/** A Home é a conversa do projeto aberto: este componente só junta as peças; cada uma cuida de uma coisa. */
export function HomePage({ client, findShortcuts }: HomePageProps) {
  const navigate = useNavigate();
  const { selected, recents, error } = useProjectSelectionContext();
  const projectId = selected?.projectId ?? null;
  const engine = useEngineStatus();
  const engineReady = isTauriRuntime() && engine.status === 'ready';
  const setup = useSetupStatus(client, projectId, engineReady);
  const aiTools = useAiToolList(client, engineReady);
  const agentInstalled = aiTools ? aiTools.some((tool) => tool.installed) : null;
  // Um aviso só para as listas da tela: tirar um item de qualquer uma delas fala por aqui e oferece o "Desfazer".
  const feedback = useUndoFeedback();

  // A conversa do projeto vive acima das rotas: o pedido, o que a pessoa marcou e o que ela escreveu sobrevivem à ida à configuração.
  const conversation = useConversation(projectId);
  const bootApi = useMemo(() => (engineReady ? createBootApi(client) : null), [client, engineReady]);
  const boot = useBoot(bootApi, conversation.bootSessions);
  const conversationApi = useMemo(() => (engineReady ? createConversationApi(client) : null), [client, engineReady]);
  const turn = useConversationTurn(conversationApi);
  const sessionApi = useMemo(() => (engineReady ? createWorkspaceSessionApi(client) : null), [client, engineReady]);
  const bootRunning = boot.state.status === 'running' || turn.state.status === 'running';
  const awaiting = useValueStore(conversation.awaiting);

  const { sessionId, session, select, start } = useOpenConversation({
    api: sessionApi,
    projectId,
    busy: () => boot.isRunning() || turn.isRunning(),
    onSwitch: () => {
      turn.reset();
      boot.dismiss();
      conversation.awaiting.set(null);
    },
    onCreateFailed: () => feedback.announce({ message: 'Não foi possível abrir uma conversa nova.' })
  });
  const { recoveries, remember } = useRecoveries(projectId);
  const activity = useHomeActivity(projectId);
  const connectionsAttention = useConnectionsAttention(client, engineReady && Boolean(selected));
  const cycle = useHomeCycle({ client, projectId, engineReady, sessionId, conversation });

  const flow = useRequestFlow({
    projectId,
    sessionId,
    boot,
    turn,
    conversation,
    session,
    modelConfigured: setup.model,
    onRecovered: remember
  });
  useIncomingRequest({
    projectId,
    engineReady,
    modelKnown: setup.model !== null,
    onRequest: flow.prepareRequest
  });
  const environmentWait = useEnvironmentWait({
    projectId,
    boot,
    conversation,
    onPrepared: setup.refresh,
    resume: flow.resumeAwaiting,
    announce: feedback.announce
  });
  const spoken = useSpokenTurn({
    turn,
    boot,
    session,
    conversation,
    sessionId,
    environment: { model: setup.model, prepare: setup.prepare, connections: setup.tools, agent: agentInstalled }
  });

  // O atalho só preenche a entrada: enviar continua sendo uma ação da pessoa, na própria entrada.
  const [prefill, setPrefill] = useState<ComposerPrefill | null>(null);
  const fillQuickStart = ({ text, kind }: QuickStart) => {
    if (text === undefined || kind === undefined) return;
    setPrefill((previous) => ({ nonce: (previous?.nonce ?? 0) + 1, text, kind }));
  };

  const conversationStarted =
    session.messages.length > 0 || boot.state.status !== 'idle' || turn.state.status !== 'idle';
  const turnCount = session.messages.length + (spoken.pendingRequest ? 1 : 0) + (spoken.kind === 'none' ? 0 : 1);
  const { scrollRef, onScroll } = useConversationViewport({
    started: conversationStarted,
    sessionId,
    turnCount,
    previewLength: turn.state.status === 'running' ? turn.state.preview.length : 0
  });

  const history = {
    client,
    engineReady,
    activityFeed: activity.feed,
    projectId,
    recentProjects: recents.length,
    bootApi,
    busy: bootRunning,
    resultBootId: spoken.resultBootId,
    onResume: flow.resumeBoot,
    onOpen: flow.openBoot,
    onRemoved: feedback.announce
  };
  const stopRequest =
    turn.state.status === 'running' ? turn.cancel : boot.state.status === 'running' ? boot.cancel : undefined;

  return (
    <div className={styles.page}>
      <div className={styles.top}>
        <HomeHeader
          project={
            <ConnectedProjectSelector
              client={client}
              facts={postureFactsOf({
                engineReady,
                prepared: setup.prepare,
                model: setup.model,
                agentInstalled,
                connections: setup.tools,
                hasProject: Boolean(selected),
                activity: activity.counts
              })}
              connectionsAttention={connectionsAttention}
            />
          }
          conversationTitle={session.state.status === 'ready' ? (session.state.session.title ?? null) : null}
          actions={
            projectId ? (
              <HomeHeaderActions
                busy={bootRunning}
                api={sessionApi}
                projectId={projectId}
                sessionId={sessionId}
                sessionVersion={session.state.status === 'ready' ? session.state.session.version : null}
                onNewConversation={() => void start()}
                onSelectConversation={select}
                renderHistory={(close) => <HomeHistoryPanel {...history} onPicked={close} />}
              />
            ) : null
          }
        />
      </div>
      {engineReady ? <HomeActivityReader client={client} onRead={activity.setFeed} /> : null}

      <div ref={scrollRef} className={styles.scroll} onScroll={(event) => onScroll(event.currentTarget)}>
        <div className={styles.thread}>
          <ErrorReportingNotice />
          {error ? (
            <InlineNotice tone="danger" title="Não foi possível abrir o projeto">
              {error}
            </InlineNotice>
          ) : null}
          {conversationStarted ? (
            <>
              <h1 className="visually-hidden">Conversa com o Spock</h1>
              <ConversationTimeline
                messages={session.messages}
                crumbs={session.crumbs}
                recoveries={recoveries}
                loading={session.state.status === 'loading'}
                busy={bootRunning}
                onOpenBoot={(bootId) => void flow.openBoot(bootId)}
                onOpenCrumb={(route) => navigate(route)}
                resultBootId={spoken.resultBootId}
                pendingRequest={spoken.pendingRequest}
                trailing={
                  spoken.kind === 'none' ? null : (
                    <ConversationTrailing
                      kind={spoken.kind}
                      turn={turn.state}
                      boot={boot.state}
                      messages={session.messages}
                      client={client}
                      bootApi={bootApi}
                      projectId={projectId}
                      conversation={conversation}
                      session={session}
                      alreadySaid={spoken.alreadySaid}
                      environmentPending={setup.prepare === false}
                      onPrepareEnvironment={environmentWait.prepareAndContinue}
                      onChoose={flow.chooseCapability}
                      onDismiss={environmentWait.dismissResult}
                      onPickTask={cycle.pickTask}
                      onFollowCycle={(targets) => cycle.follow(targets)}
                      onRemoved={feedback.announce}
                    />
                  )
                }
                renderReads={(message) => (
                  <MessageReads
                    message={message}
                    messages={session.messages}
                    explainedAnswerId={spoken.explainedAnswerId}
                  />
                )}
              />
            </>
          ) : (
            <ConversationWelcome projectName={selected?.displayName ?? null}>
              {projectId ? (
                <QuickStarts onFill={fillQuickStart} onRun={flow.runProjectShortcut} busy={bootRunning} />
              ) : (
                <HomeHistoryPanel {...history} />
              )}
            </ConversationWelcome>
          )}
          {projectId && engineReady ? <ConversationCycle client={client} projectId={projectId} cycle={cycle} /> : null}
        </div>
      </div>

      <div className={styles.dock}>
        <div className={styles.thread}>
          <RequestComposer
            prefill={prefill}
            findShortcuts={findShortcuts}
            onRequest={boot.available ? flow.prepareRequest : undefined}
            lastRequestText={spoken.lastRequestText}
            busy={bootRunning}
            onStop={stopRequest}
            readiness={{ modelConfigured: setup.model, agentInstalled }}
            initialText={conversation.draft.get()}
            onTextChange={conversation.draft.set}
            notices={
              <ComposerNotices
                client={client}
                projectId={projectId}
                engineReady={engineReady}
                noModel={setup.model === false && agentInstalled === false && !conversationStarted}
                environmentUnprepared={setup.prepare === false}
                environmentWait={environmentWait}
              />
            }
          />
          <ConversationAwaiting
            api={bootApi}
            projectId={projectId}
            awaiting={awaiting}
            busy={bootRunning}
            onResume={flow.resumeAwaiting}
            onCancel={() => conversation.awaiting.set(null)}
          />
        </div>
      </div>
      <UndoFeedback feedback={feedback} />
    </div>
  );
}
