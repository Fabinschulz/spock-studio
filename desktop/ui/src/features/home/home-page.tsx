import { AiWaysCard, hasAiWay, useAiToolList, usableAgents } from '@/features/agents';
import { AttachmentInsightsPanel } from '@/features/attachment-insights';
import {
  ASK_STARTERS,
  RequestComposer,
  type AskKind,
  type AskStarter,
  type ComposerPrefill,
  type ComposerRequest,
  type ComposerShortcut
} from '@/features/ask';
import {
  BootResultCard,
  createBootApi,
  offersOpenItems,
  OpenItemsPicker,
  RecentBoots,
  taskGoal,
  useBoot
} from '@/features/boot';
import { ErrorReportingNotice } from '@/features/error-reporting';
import { RecentProjectsList, useProjectSelectionContext } from '@/features/project-selection';
import { ConversationTimeline, createWorkspaceSessionApi, useWorkspaceSession } from '@/features/workspace-session';
import { isTauriRuntime, type EngineClient } from '@/shared/api';
import { handoffState, pathTo, paths } from '@/shared/routing';
import { InlineNotice, LoadingState, UndoFeedback } from '@/shared/components';
import { useEngineStatus, useUndoFeedback } from '@/shared/hooks';
import { Button } from '@mariliz/ui-kit';
import { useMemo, useRef, useState } from 'react';
import { Link, useNavigate } from 'react-router';

import { HomeExplore, type HomeArea } from './explore';
import { HomeHeader } from './home-header';
import styles from './home-page.module.scss';
import { journeysFor, type Journey } from './journey-grid';
import { capabilitiesFor, type SpockCapability } from './spock-capabilities/capabilities';
import { SpockCapabilitiesGrid } from './spock-capabilities/spock-capabilities-grid';
import { HomeOverview } from './overview';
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
const PROJECT_JOURNEY = 'project-overview';

interface HomePageProps {
  client: EngineClient;
  /** Telas que combinam com o texto da entrada de pedidos; quem conhece o menu é a camada de cima. */
  findShortcuts?: (text: string) => readonly ComposerShortcut[];
  /** As áreas do menu para o diretório "Explorar o Spock"; sem elas o bloco não aparece. */
  areas?: readonly HomeArea[];
}

export function HomePage({ client, findShortcuts, areas = [] }: HomePageProps) {
  const navigate = useNavigate();
  const { selected, recents, pick, error, setSwitcherOpen } = useProjectSelectionContext();
  const engine = useEngineStatus();
  const engineReady = isTauriRuntime() && engine.status === 'ready';
  const setup = useSetupStatus(client, selected?.projectId ?? null, engineReady);
  const aiTools = useAiToolList(client, engineReady);
  const agentInstalled = aiTools ? aiTools.some((tool) => tool.installed) : null;
  const setupGuide = useSetupGuidePreference();
  const bootApi = useMemo(() => (engineReady ? createBootApi(client) : null), [client, engineReady]);
  const boot = useBoot(bootApi);
  const sessionApi = useMemo(() => (engineReady ? createWorkspaceSessionApi(client) : null), [client, engineReady]);
  const session = useWorkspaceSession(sessionApi, selected?.projectId ?? null);
  const lastProject = useRef<string | null>(null);
  const [prefill, setPrefill] = useState<ComposerPrefill | null>(null);
  // A lista completa só abre sob pedido: o cartão do próximo passo já basta na maioria das visitas.
  const [checklistOpen, setChecklistOpen] = useState(false);
  // Um aviso só para as listas da tela: tirar um item de qualquer uma delas fala por aqui e oferece o "Desfazer".
  const feedback = useUndoFeedback();

  // O cartão só preenche a entrada: enviar continua sendo uma ação da pessoa, na própria entrada.
  const pickStarter = (starter: AskStarter) =>
    setPrefill((previous) => ({ nonce: (previous?.nonce ?? 0) + 1, text: starter.example, kind: starter.kind }));

  const capabilityContext = {
    hasProject: selected !== null,
    hasRecents: recents.length > 0
  };

  const activateCapability = async (capability: SpockCapability) => {
    const action = capability.action;
    if (action.type === 'pickProject') {
      await pickAndConfigure();
      return;
    }
    if (action.type === 'starter') {
      const starter = ASK_STARTERS.find((entry) => entry.kind === action.kind);
      if (starter) pickStarter(starter);
      return;
    }
    if (action.type === 'journey') {
      const journey = journeysFor(capabilityContext).find((entry) => entry.id === action.id);
      if (journey) await startJourney(journey);
      return;
    }
    if (action.type === 'navigate') {
      if (action.needsProject && !selected) {
        const project = await pick();
        if (!project) return;
      }
      navigate(action.to);
    }
  };

  const startJourney = async (journey: Journey) => {
    const project = journey.needsProject ? (selected ?? (await pick())) : selected;
    if (journey.needsProject && !project) return;
    // "Analisar o projeto" é o Project Boot: reúne o contexto e diz o que está pronto. Se o motor não responder, abre a tela.
    if (journey.id === PROJECT_JOURNEY && project) {
      if (boot.isRunning()) return;
      lastProject.current = project.projectId;
      if (await boot.project(project.projectId)) return;
    }
    navigate(journey.to);
  };

  // Boots que recuperam outro: chip "Retomada" na timeline (sem persistir no contrato da sessão).
  const [recoveries, setRecoveries] = useState<Record<string, string>>({});
  const [recoveriesProjectId, setRecoveriesProjectId] = useState(selected?.projectId);
  if (selected?.projectId !== recoveriesProjectId) {
    setRecoveriesProjectId(selected?.projectId);
    setRecoveries({});
  }

  const rememberTurn = async (
    projectId: string | undefined,
    text: string,
    record: { id: string; result?: { headline?: string } | null; recoversBootId?: string | null },
    attachments?: ComposerRequest['attachments']
  ) => {
    if (!projectId) return;
    if (record.recoversBootId) {
      const recovered = record.recoversBootId;
      setRecoveries((prev) => (prev[record.id] === recovered ? prev : { ...prev, [record.id]: recovered }));
    }
    await session.append([
      {
        role: 'user',
        text,
        ...(attachments && attachments.length > 0 ? { attachments } : {})
      },
      { role: 'assistant', text: record.result?.headline ?? null, bootId: record.id }
    ]);
  };

  const prepareRequest = async (request: ComposerRequest) => {
    // Já há um pedido em preparo: este é descartado, e a tela não navega no lugar do primeiro.
    if (boot.isRunning()) return true;
    lastProject.current = request.projectId;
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
    if (!selected || boot.isRunning()) return null;
    lastProject.current = selected.projectId;
    const record = await boot.resume(selected.projectId, bootId);
    if (record) await rememberTurn(selected.projectId, record.request ?? '', record);
    return record;
  };

  const openBoot = async (bootId: string) => {
    if (!selected || boot.isRunning()) return null;
    lastProject.current = selected.projectId;
    return boot.open(selected.projectId, bootId);
  };

  const chooseCapability = (capabilityId: string) => {
    if (boot.state.status !== 'ready') return;
    const text = boot.state.text;
    const projectId = lastProject.current ?? selected?.projectId ?? undefined;
    void (async () => {
      const record = await boot.request({ projectId, text, capabilityId });
      if (record) await rememberTurn(projectId, text, record);
    })();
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

  const headerMeta =
    setupVisible && setupPending ? `${countDone(guide)} de ${SETUP_STEPS.length} primeiros passos` : null;

  return (
    <div className={styles.page}>
      <div className={styles.canvas}>
        <HomeHeader
          projectName={selected?.displayName ?? null}
          projectPath={selected?.displayPath ?? null}
          meta={headerMeta}
          facts={
            engineReady
              ? {
                  harness: setup.prepare,
                  model: setup.model,
                  agent: agentInstalled,
                  connections: setup.tools
                }
              : null
          }
          actions={
            selected ? (
              <Button variant="outlined" size="small" onClick={() => setSwitcherOpen(true)}>
                Trocar projeto
              </Button>
            ) : (
              <Button variant="outlined" size="small" onClick={() => void pickAndConfigure()}>
                Abrir projeto
              </Button>
            )
          }
        />

        <ErrorReportingNotice />
        {error ? (
          <InlineNotice tone="danger" title="Não foi possível abrir o projeto">
            {error}
          </InlineNotice>
        ) : null}

        <div className={styles.composer}>
          {session.available ? (
            <ConversationTimeline
              messages={session.messages}
              crumbs={session.crumbs}
              recoveries={recoveries}
              loading={session.state.status === 'loading'}
              busy={boot.state.status === 'running'}
              onOpenBoot={(bootId) => void openBoot(bootId)}
              onOpenCrumb={(route) => navigate(route)}
            />
          ) : null}
          <RequestComposer
            prefill={prefill}
            findShortcuts={findShortcuts}
            onRequest={boot.available ? prepareRequest : undefined}
            busy={boot.state.status === 'running'}
            readiness={{ modelConfigured: setup.model, agentInstalled }}
          />
          {boot.state.status === 'running' ? <LoadingState>{boot.state.label}</LoadingState> : null}
          {boot.state.status === 'failed' ? (
            <InlineNotice tone="danger">
              <p>{boot.state.message}</p>
              <p>
                Tente de novo; se continuar, veja o <Link to={pathTo('settingsDiagnostics')}>Diagnóstico</Link>.
              </p>
            </InlineNotice>
          ) : null}
          {boot.state.status === 'ready' ? (
            <BootResultCard
              record={boot.state.record}
              onOpen={(route) => {
                const ready = boot.state.status === 'ready' ? boot.state : null;
                const label = ready?.record.result?.routeLabel ?? 'Abrir';
                const bootId = ready?.record.id;
                if (bootId) void session.appendCrumbs([{ route, label, bootId }]);
                navigate(route, { state: handoffState(ready?.text ?? '') });
              }}
              onChoose={chooseCapability}
              onDismiss={boot.dismiss}
            >
              {bootApi && selected && offersOpenItems(boot.state.record) ? (
                <OpenItemsPicker
                  key={selected.projectId}
                  api={bootApi}
                  projectId={selected.projectId}
                  onPick={(item) => navigate(pathTo('engineeringRequest'), { state: handoffState(taskGoal(item)) })}
                  onRemoved={feedback.announce}
                  renderPreviewExtras={(item) => (
                    <AttachmentInsightsPanel client={client} projectId={selected.projectId} taskKey={item.key} />
                  )}
                />
              ) : null}
            </BootResultCard>
          ) : null}
        </div>

        {nextStep && !showFullChecklist ? (
          nextStep.id === 'model' ? (
            // As duas vias lado a lado, no lugar do cartão de um botão só: é a escolha que destrava o pedido.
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
        ) : null}
        {showFullChecklist ? (
          <SetupChecklist status={guide} onPickProject={() => void pickAndConfigure()} onDismiss={dismissSetup} />
        ) : null}
        {setupPending && setupGuide === 'hidden' ? (
          <p className={styles.restore}>
            <Button variant="text" color="inherit" size="small" onClick={showSetup}>
              Mostrar os primeiros passos
            </Button>
          </p>
        ) : null}

        <HomeOverview
          client={client}
          engineReady={engineReady}
          recentProjects={recents.length}
          onRemoved={feedback.announce}
          projects={<RecentProjectsList onRemoved={feedback.announce} />}
          requests={
            bootApi && selected ? (
              <RecentBoots
                api={bootApi}
                projectId={selected.projectId}
                busy={boot.state.status === 'running'}
                refreshKey={boot.state.status === 'ready' ? boot.state.record.id : null}
                onResume={resumeBoot}
                onOpen={openBoot}
                onRemoved={feedback.announce}
              />
            ) : null
          }
        />

        <SpockCapabilitiesGrid
          capabilities={capabilitiesFor(capabilityContext)}
          onActivate={(capability) => void activateCapability(capability)}
        />

        <HomeExplore areas={areas} hasProject={selected !== null} />
      </div>
      <UndoFeedback feedback={feedback} />
    </div>
  );
}
