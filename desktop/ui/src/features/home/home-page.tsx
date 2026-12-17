import { useAiToolList } from '@/features/agents';
import { useConnectionsAttention } from '@/features/connections-hub';
import { countOpenActivity, useActivityFeed, type ActivityCounts, type ActivityFeed } from '@/features/runs';
import { AttachmentInsightsPanel } from '@/features/attachment-insights';
import {
  RequestComposer,
  type AskKind,
  type ComposerPrefill,
  type ComposerRequest,
  type ComposerShortcut,
  suggestAskKind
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
  ConversationReads,
  ConversationTurnDetails,
  ConversationTurnProgress,
  createConversationApi,
  unchangedReads,
  useConversationTurn
} from '@/features/conversation-turn';
import type { CycleTarget } from '@/features/engineering-cycle';
import type { StartedRequest } from '@/features/engineering-request';
import { ErrorReportingNotice } from '@/features/error-reporting';
import { RecentProjectsList, useProjectSelectionContext } from '@/features/project-selection';
import {
  ConversationList,
  ConversationTimeline,
  createWorkspaceSessionApi,
  useWorkspaceSession
} from '@/features/workspace-session';
import { isTauriRuntime, type EngineClient } from '@/shared/api';
import { DEFAULT_SESSION_ID, type BootRecord, type OpenWorkItem, type WorkspaceSessionMessage } from '@/shared/schema';
import { executionPath, handoffState, pathTo, paths, readHandoff, returnState } from '@/shared/routing';
import { AppIcon, Disclosure, IconAction, InlineNotice, UndoFeedback } from '@/shared/components';
import { useEngineStatus, useUndoFeedback } from '@/shared/hooks';
import { MOTION, motionAllowed, staggerIn, useMotion } from '@/shared/motion';
import { readPreference, savePreference, useValueStore } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useEffect, useMemo, useRef, useState, type Dispatch, type SetStateAction } from 'react';
import { useLocation, useNavigate } from 'react-router';

import { AwaitingNotice, useAwaitingResume } from './awaiting-request';
import { ConversationCycle, useHomeCycle } from './cycle-resume';
import { ConversationWelcome, HomeHeader, type HomeWorkspaceFacts } from './home-header';
import { HomeHistory } from './home-history';
import styles from './home-page.module.scss';
import { HomeOverview } from './overview';
import { ProjectSelector } from './project-selector';
import { QuickStarts, type QuickStart } from './quick-starts';
import { PrepareEnvironmentNotice } from './prepare-environment';
import { SETUP_STEPS, useSetupStatus } from './setup-checklist';
import { earlierReads, environmentSignature, lastTurnAnswerId, useAlreadySaid } from './told-notices';

// O tipo de atividade que a pessoa marcou de propósito vira a capacidade do Spock direto, sem interpretar o texto.
const CAPABILITY_BY_KIND: Record<AskKind, string> = {
  request: 'engineering.request',
  agent: 'engineering.code_question',
  assistant: 'management.assistant',
  idea: 'ideas.idea_to_project'
};
// A conversa aberta de cada projeto volta a ser a mesma ao reabrir o app.
const conversationKey = (projectId: string) => `spock.home.conversation.${projectId}`;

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
  const { selected, recents, pick, error, setSwitcherOpen } = useProjectSelectionContext();
  const engine = useEngineStatus();
  const engineReady = isTauriRuntime() && engine.status === 'ready';
  const setup = useSetupStatus(client, selected?.projectId ?? null, engineReady);
  // O aviso de preparação fica depois de gravar, para mostrar o resultado; sai quando a pessoa o fecha ou troca de projeto.
  const [preparedProjectId, setPreparedProjectId] = useState<string | null>(null);
  const [environmentWait, setEnvironmentWait] = useState<{
    projectId: string;
    bootId: string;
    text: string;
    capabilityId: string;
  } | null>(null);
  const [prepareSignal, setPrepareSignal] = useState(0);
  const aiTools = useAiToolList(client, engineReady);
  const agentInstalled = aiTools ? aiTools.some((tool) => tool.installed) : null;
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
  const [sessionId, setSessionId] = useState(() =>
    selected ? (readPreference(conversationKey(selected.projectId)) ?? DEFAULT_SESSION_ID) : DEFAULT_SESSION_ID
  );
  const session = useWorkspaceSession(sessionApi, selected?.projectId ?? null, sessionId);
  const lastProject = useRef<string | null>(null);
  const [prefill, setPrefill] = useState<ComposerPrefill | null>(null);
  // Um aviso só para as listas da tela: tirar um item de qualquer uma delas fala por aqui e oferece o "Desfazer".
  const feedback = useUndoFeedback();

  // O atalho só preenche a entrada: enviar continua sendo uma ação da pessoa, na própria entrada.
  const fillQuickStart = (start: QuickStart) => {
    if (start.text === undefined || start.kind === undefined) return;
    const { text, kind } = start;
    setPrefill((previous) => ({ nonce: (previous?.nonce ?? 0) + 1, text, kind }));
  };

  const cycle = useHomeCycle({
    client,
    projectId: selected?.projectId ?? null,
    engineReady,
    sessionId,
    conversation
  });
  const followPlan = (targets: readonly CycleTarget[]) => cycle.follow(targets);
  // Escolher uma tarefa prepara o pedido dela aqui mesmo; iniciar leva ao ciclo da tarefa, sem sair da conversa.
  // O Boot que mostrou a lista de tarefas; o pedido aberto a partir dela o leva até a execução.
  const bootRecordId = 'record' in boot.state ? boot.state.record.id : undefined;
  const pickTask = (item: OpenWorkItem, bootId?: string) =>
    cycle.openRequest({ goal: taskGoal(item), taskType: item.type, ...(bootId ? { bootId } : {}) });
  const startedTask = ({ runId, cycleKey }: StartedRequest) => {
    cycle.closeRequest();
    if (cycleKey) cycle.follow([{ key: cycleKey, blockedBy: null }], runId);
    else navigate(executionPath(runId));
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
    // Cada projeto tem as próprias conversas: trocar de projeto nunca leva a conversa do outro.
    setSessionId(
      selected ? (readPreference(conversationKey(selected.projectId)) ?? DEFAULT_SESSION_ID) : DEFAULT_SESSION_ID
    );
  }

  // O turno vai para a conversa aberta; se o envio acabou de abrir outro projeto, para a conversa padrão dele.
  const sessionFor = (projectId: string) => (projectId === selected?.projectId ? sessionId : undefined);

  const selectConversation = (next: string) => {
    if (!selected || boot.isRunning() || turn.isRunning()) return;
    turn.reset();
    boot.dismiss();
    conversation.awaiting.set(null);
    setSessionId(next);
    savePreference(conversationKey(selected.projectId), next);
  };

  // Uma conversa ainda vazia já é a nova: não empilha conversas sem mensagem.
  const startConversation = async () => {
    if (!selected || !sessionApi || boot.isRunning() || turn.isRunning()) return;
    if (session.state.status === 'ready' && session.messages.length === 0) return;
    try {
      const created = await sessionApi.create(selected.projectId);
      selectConversation(created.sessionId);
    } catch {
      feedback.announce({ message: 'Não foi possível abrir uma conversa nova.' });
    }
  };

  // Quem grava o turno na conversa é o motor, quando o Boot termina (ADR-0019); o pedido só diz em qual conversa. Um projeto que
  // acabou de abrir ainda não tem conversa escolhida: o turno vai para a padrão dele.
  const conversationFor = (projectId: string | undefined) =>
    projectId ? (sessionFor(projectId) ?? DEFAULT_SESSION_ID) : undefined;

  const settleTurn = async (projectId: string | undefined, text: string, record: BootRecord) => {
    if (!projectId) return;
    // Um pedido que parou por falta de conexão fica esperando; qualquer outro resultado encerra a espera.
    // A espera pertence ao projeto do pedido, que pode ainda não ser o aberto quando o resultado chega.
    conversation.of(projectId).awaiting.set(awaitingFromRecord(record, text));
    if (record.recoversBootId) {
      const recovered = record.recoversBootId;
      setRecoveries((prev) => (prev[record.id] === recovered ? prev : { ...prev, [record.id]: recovered }));
    }
    await session.refresh(projectId);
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
      if (await turn.ask(request.projectId, request.text, sessionFor(request.projectId))) {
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
      sessionId: conversationFor(request.projectId),
      ...(request.explicit ? { capabilityId: CAPABILITY_BY_KIND[request.kind] } : {}),
      ...(request.attachments && request.attachments.length > 0 ? { attachments: request.attachments } : {})
    });
    if (record) await settleTurn(request.projectId, request.text, record);
    return record !== null;
  };

  // Um pedido escrito na paleta de comandos chega por aqui e segue o mesmo caminho da entrada: o Boot (ou o turno de conversa, com
  // modelo) decide o que fazer, não uma heurística da interface. Espera o motor dizer se há modelo, mas não para sempre.
  const location = useLocation();
  // Só vale na própria Home: o estado de outra rota é de quem o recebe.
  const incoming = location.pathname === paths.home ? readHandoff(location.state) : null;
  const [setupWaited, setSetupWaited] = useState(false);
  const handled = useRef<string | null>(null);
  useEffect(() => {
    if (!incoming) return;
    const timer = window.setTimeout(() => setSetupWaited(true), 2500);
    return () => window.clearTimeout(timer);
  }, [incoming]);
  const incomingReady = Boolean(incoming && selected && engineReady && (setup.model !== null || setupWaited));
  useEffect(() => {
    if (!incoming || !selected || !incomingReady || handled.current === location.key) return;
    handled.current = location.key;
    // O texto não fica no histórico de navegação: voltar a esta tela não reenvia o pedido.
    navigate(location.pathname, { replace: true, state: null });
    void prepareRequest({
      projectId: selected.projectId,
      text: incoming,
      kind: suggestAskKind(incoming),
      explicit: false
    });
  });

  // O Boot antigo volta ao mesmo cartão do pedido novo; `null` quando já há um em preparo ou o motor não respondeu.
  const resumeBoot = async (bootId: string) => {
    if (!selected || boot.isRunning() || turn.isRunning()) return null;
    turn.reset();
    lastProject.current = selected.projectId;
    const record = await boot.resume(selected.projectId, bootId, conversationFor(selected.projectId));
    if (record) await settleTurn(selected.projectId, record.request ?? '', record);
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
      const record = await boot.request({ projectId, text, capabilityId, sessionId: conversationFor(projectId) });
      if (record) await settleTurn(projectId, text, record);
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
        sessionId: conversationFor(selected.projectId),
        ...(shortcut.capabilityId ? { capabilityId: shortcut.capabilityId } : {})
      });
      if (record) await settleTurn(selected.projectId, shortcut.text, record);
    })();
  };

  // A conexão que faltava existe: o pedido volta a rodar como a pessoa o escreveu, e a conversa continua de onde parou.
  const resumeAwaiting = (request: Pick<AwaitingRequest, 'text' | 'capabilityId'>) => {
    if (!selected || boot.isRunning() || turn.isRunning()) return;
    turn.reset();
    conversation.awaiting.set(null);
    lastProject.current = selected.projectId;
    void (async () => {
      const record = await boot.request({
        projectId: selected.projectId,
        text: request.text,
        capabilityId: request.capabilityId,
        sessionId: conversationFor(selected.projectId),
        continuesTurn: true
      });
      if (record) await settleTurn(selected.projectId, request.text, record);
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
    setEnvironmentWait(null);
  };

  // O pedido que parou no aviso do ambiente: o Spock prepara com a confirmação da pessoa e o refaz sozinho em seguida.
  const prepareAndContinue = () => {
    if (!selected || boot.state.status !== 'ready') return;
    const { record, text } = boot.state;
    const capabilityId = record.intent?.capabilityId;
    if (!capabilityId || text.trim() === '') return;
    setEnvironmentWait({ projectId: selected.projectId, bootId: record.id, text: text.trim(), capabilityId });
    setPrepareSignal((signal) => signal + 1);
  };
  // O fim do preparo chega por um retorno guardado no clique: o que vale é o estado de agora.
  const latestWait = useRef({ wait: environmentWait, bootState: boot.state });
  useEffect(() => {
    latestWait.current = { wait: environmentWait, bootState: boot.state };
  });
  const continueAfterPrepare = () => {
    const { wait, bootState } = latestWait.current;
    setEnvironmentWait(null);
    if (!wait || wait.projectId !== selected?.projectId) return;
    // Quem seguiu para outro pedido enquanto o ambiente era gravado não quer o antigo de volta.
    if (bootState.status !== 'ready' || bootState.record.id !== wait.bootId) return;
    feedback.announce({ message: 'Ambiente preparado. Retomando o seu pedido.' });
    resumeAwaiting(wait);
  };

  const pickAndConfigure = async () => {
    if (await pick()) navigate(SETUP_STEPS[0]!.to);
  };
  const switchProject = () => {
    if (recents.length > 0) setSwitcherOpen(true);
    else void pickAndConfigure();
  };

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

  const [historyOpen, setHistoryOpen] = useState(false);
  const conversationStarted =
    session.messages.length > 0 || boot.state.status !== 'idle' || turn.state.status !== 'idle';
  const lastRequestText = [...session.messages].reverse().find((message) => message.role === 'user')?.text ?? null;
  const conversationTitle = session.state.status === 'ready' ? (session.state.session.title ?? null) : null;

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
  // O motor refaz os avisos de ambiente a cada pedido; o que a conversa já disse aparece recolhido, não de novo à vista.
  const alreadySaid = useAlreadySaid(
    conversation,
    sessionId,
    boot.state.status === 'ready' ? boot.state.record : null,
    environmentSignature({
      model: setup.model,
      prepare: setup.prepare,
      connections: setup.tools,
      agent: agentInstalled
    })
  );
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
                ...handoffState(ready?.text ?? '', undefined, bootId),
                ...(waiting ? returnState({ to: 'home', label: 'a conversa' }) : {})
              }
            });
          }}
          onPrepareEnvironment={setup.prepare === false ? prepareAndContinue : undefined}
          onChoose={chooseCapability}
          onDismiss={dismissResult}
          alreadySaid={alreadySaid}
        >
          {bootApi && selected && offersOpenItems(boot.state.record) ? (
            <OpenItemsPicker
              key={selected.projectId}
              api={bootApi}
              projectId={selected.projectId}
              onPick={(item) => pickTask(item, bootRecordId)}
              onRemoved={feedback.announce}
              onFollowCycle={followPlan}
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
            onPick={pickTask}
            onRemoved={feedback.announce}
            onFollowCycle={followPlan}
            selectionMemory={conversation.selection}
            viewMemory={conversation.taskView}
            initialMine={toolsAskForMine(turn.state.turn.tools)}
          />
        ) : null}
        <Disclosure summary="Ver como o Spock chegou nisso">
          <ConversationTurnDetails
            turn={turn.state.turn}
            unchanged={unchangedReads(
              earlierReads(session.messages, lastTurnAnswerId(session.messages)),
              turn.state.turn.tools
            )}
          />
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
      <ConversationTurnProgress stage={turn.state.stage} tools={turn.state.tools} preview={turn.state.preview} />
    ) : turn.state.status === 'cancelled' ? (
      <InlineNotice tone="info">
        Você parou o pedido antes da resposta. Nada dele ficou guardado na conversa.
      </InlineNotice>
    ) : boot.state.status === 'running' ? (
      <BootProgressList label={boot.state.label} progress={boot.state.progress} />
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
  // De onde veio cada resposta que a conversa guardou. A do turno que acabou de terminar já aparece no fim da conversa, com o
  // modelo e o custo: repetir na mensagem seria mostrar a mesma lista duas vezes.
  const explainedAnswerId =
    turnOutcome !== null && trailing === turnOutcome
      ? session.messages
          .slice()
          .reverse()
          .find((message) => message.role === 'assistant' && !message.bootId)?.id
      : undefined;
  const renderReads = (message: WorkspaceSessionMessage) =>
    message.id === explainedAnswerId ? null : (
      <Disclosure summary="Ver como o Spock chegou nisso">
        <ConversationReads
          tools={message.tools}
          unchanged={unchangedReads(earlierReads(session.messages, message.id), message.tools)}
        />
      </Disclosure>
    );

  // Os avisos ficam junto do campo, onde a pessoa está olhando, e só quando mudam o que acontece com o pedido.
  // O aviso de "sem modelo" abre a conversa; depois dela o campo só mantém o chip, e cada resposta já diz o que fez sem o modelo.
  const noModel = setup.model === false && agentInstalled === false && !conversationStarted;
  const composerNotices =
    engineReady && selected && (noModel || setup.prepare === false || preparedProjectId === selected.projectId) ? (
      <div className={styles.notices}>
        {noModel ? (
          <InlineNotice tone="warning">
            Nenhum modelo conectado: o Spock responde pelas leituras do projeto, sem conversar.{' '}
            <Button variant="text" size="small" href={paths.connectionsModels}>
              Configurar o modelo
            </Button>
          </InlineNotice>
        ) : null}
        {setup.prepare === false || preparedProjectId === selected.projectId ? (
          <PrepareEnvironmentNotice
            key={selected.projectId}
            client={client}
            projectId={selected.projectId}
            onPrepared={() => {
              setPreparedProjectId(selected.projectId);
              setup.refresh();
              continueAfterPrepare();
            }}
            onClose={() => {
              setPreparedProjectId(null);
              setEnvironmentWait(null);
            }}
            onDeclined={() => setEnvironmentWait(null)}
            startSignal={prepareSignal}
            resumesRequest={environmentWait?.projectId === selected.projectId}
          />
        ) : null}
      </div>
    ) : null;

  // Movimento só onde diz algo: a conversa que abre, a fala nova que chega e a rolagem que acompanha a última.
  const scrollRef = useRef<HTMLDivElement>(null);
  const stickToEnd = useRef(true);
  const shownTurns = useRef(0);
  const turnCount = session.messages.length + (pendingRequest ? 1 : 0) + (trailing ? 1 : 0);
  const preview = turn.state.status === 'running' ? turn.state.preview.length : 0;

  useMotion(scrollRef, () => {
    if (!conversationStarted) staggerIn('[data-reveal] > *', { duration: MOTION.slow });
  }, [conversationStarted, sessionId]);

  useMotion(scrollRef, () => {
    const turns = scrollRef.current?.querySelectorAll('[data-turn]') ?? [];
    const added = Math.min(turns.length - shownTurns.current, 6);
    shownTurns.current = turns.length;
    if (added > 0) staggerIn(Array.from(turns).slice(-added));
  }, [turnCount, sessionId]);

  // Quem rolou para ler o começo não é puxado de volta; quem está no fim acompanha a resposta enquanto ela chega.
  useEffect(() => {
    const element = scrollRef.current;
    if (!element || typeof element.scrollTo !== 'function') return;
    // Sem conversa, a tela começa do topo (boas-vindas e recentes); com conversa, vai para a última fala.
    if (!conversationStarted) {
      stickToEnd.current = true;
      element.scrollTo({ top: 0 });
      return;
    }
    if (!stickToEnd.current) return;
    element.scrollTo({ top: element.scrollHeight, behavior: motionAllowed() && preview === 0 ? 'smooth' : 'auto' });
  }, [conversationStarted, turnCount, preview, sessionId]);

  const stopRequest =
    turn.state.status === 'running' ? turn.cancel : boot.state.status === 'running' ? boot.cancel : undefined;

  const headerActions = selected ? (
    <>
      <IconAction label="Nova conversa" size="medium" disabled={bootRunning} onClick={() => void startConversation()}>
        <AppIcon name="newConversation" />
      </IconAction>
      <HomeHistory open={historyOpen} onOpen={() => setHistoryOpen(true)} onClose={() => setHistoryOpen(false)}>
        {sessionApi ? (
          <ConversationList
            api={sessionApi}
            projectId={selected.projectId}
            currentSessionId={sessionId}
            refreshKey={session.state.status === 'ready' ? session.state.session.version : null}
            onSelect={(next) => {
              setHistoryOpen(false);
              selectConversation(next);
            }}
            onRemoved={(removed) => {
              if (removed === sessionId) selectConversation(DEFAULT_SESSION_ID);
            }}
          />
        ) : null}
        <Disclosure summary="Pedidos anteriores e atividades">{history}</Disclosure>
      </HomeHistory>
    </>
  ) : null;

  return (
    <div className={styles.page}>
      <div className={styles.top}>
        <HomeHeader
          project={
            <ProjectSelector
              client={client}
              projectId={selected?.projectId ?? null}
              projectName={selected?.displayName ?? null}
              facts={postureFacts}
              connectionsAttention={connectionsAttention}
              onOpen={() => void pickAndConfigure()}
              onSwitch={switchProject}
            />
          }
          conversationTitle={conversationTitle}
          actions={headerActions}
        />
      </div>
      {engineReady ? (
        <HomeActivityReader client={client} setFeed={setActivityFeed} setCounts={setActivityCounts} />
      ) : null}

      <div
        ref={scrollRef}
        className={styles.scroll}
        onScroll={(event) => {
          const element = event.currentTarget;
          stickToEnd.current = element.scrollHeight - element.scrollTop - element.clientHeight < 80;
        }}
      >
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
                onOpenBoot={(bootId) => void openBoot(bootId)}
                onOpenCrumb={(route) => navigate(route)}
                resultBootId={readyBootId}
                pendingRequest={pendingRequest}
                trailing={trailing}
                renderReads={renderReads}
              />
            </>
          ) : (
            <ConversationWelcome projectName={selected?.displayName ?? null}>
              {selected ? (
                <QuickStarts onFill={fillQuickStart} onRun={runProjectShortcut} busy={bootRunning} />
              ) : (
                history
              )}
            </ConversationWelcome>
          )}
          {selected && engineReady ? (
            <ConversationCycle
              client={client}
              projectId={selected.projectId}
              cycle={cycle}
              onStarted={startedTask}
              onOpenFullForm={(goal, taskType, bootId) =>
                navigate(pathTo('engineeringRequest'), { state: handoffState(goal, taskType, bootId) })
              }
            />
          ) : null}
        </div>
      </div>

      <div className={styles.dock}>
        <div className={styles.thread}>
          <RequestComposer
            prefill={prefill}
            findShortcuts={findShortcuts}
            onRequest={boot.available ? prepareRequest : undefined}
            lastRequestText={lastRequestText}
            busy={bootRunning}
            onStop={stopRequest}
            readiness={{ modelConfigured: setup.model, agentInstalled }}
            initialText={conversation.draft.get()}
            onTextChange={conversation.draft.set}
            notices={composerNotices}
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
      </div>
      <UndoFeedback feedback={feedback} />
    </div>
  );
}
