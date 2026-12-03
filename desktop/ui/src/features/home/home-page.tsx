import { useAgentInstalled } from '@/features/agents';
import {
  RequestComposer,
  type AskKind,
  type AskStarter,
  type ComposerPrefill,
  type ComposerRequest,
  type ComposerShortcut
} from '@/features/ask';
import { BootResultCard, createBootApi, RecentBoots, useBoot } from '@/features/boot';
import { ErrorReportingNotice } from '@/features/error-reporting';
import { RecentShortcuts, useProjectSelectionContext } from '@/features/project-selection';
import { isTauriRuntime, type EngineClient } from '@/shared/api';
import { handoffState, pathTo } from '@/shared/routing';
import { InlineNotice, LoadingState } from '@/shared/components';
import { useEngineStatus } from '@/shared/hooks';
import { Button } from '@mariliz/ui-kit';
import { useMemo, useRef, useState } from 'react';
import { Link, useNavigate } from 'react-router';

import { CapabilityCards } from './capability-cards';
import { Hero } from './hero';
import styles from './home-page.module.scss';
import { JourneyGrid, journeysFor, type Journey } from './journey-grid';
import { RecentActivity } from './recent-activity';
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
}

export function HomePage({ client, findShortcuts }: HomePageProps) {
  const navigate = useNavigate();
  const { selected, recents, pick, error } = useProjectSelectionContext();
  const engine = useEngineStatus();
  const engineReady = isTauriRuntime() && engine.status === 'ready';
  const setup = useSetupStatus(client, selected?.projectId ?? null, engineReady);
  const agentInstalled = useAgentInstalled(client, engineReady);
  const setupGuide = useSetupGuidePreference();
  const bootApi = useMemo(() => (engineReady ? createBootApi(client) : null), [client, engineReady]);
  const boot = useBoot(bootApi);
  const lastProject = useRef<string | null>(null);
  const [prefill, setPrefill] = useState<ComposerPrefill | null>(null);
  // A lista completa só abre sob pedido: o cartão do próximo passo já basta na maioria das visitas.
  const [checklistOpen, setChecklistOpen] = useState(false);

  // O cartão só preenche a entrada: enviar continua sendo uma ação da pessoa, na própria entrada.
  const pickStarter = (starter: AskStarter) =>
    setPrefill((previous) => ({ nonce: (previous?.nonce ?? 0) + 1, text: starter.example, kind: starter.kind }));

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

  const prepareRequest = async (request: ComposerRequest) => {
    // Já há um pedido em preparo: este é descartado, e a tela não navega no lugar do primeiro.
    if (boot.isRunning()) return true;
    lastProject.current = request.projectId;
    const record = await boot.request({
      projectId: request.projectId,
      text: request.text,
      ...(request.explicit ? { capabilityId: CAPABILITY_BY_KIND[request.kind] } : { hint: request.kind })
    });
    return record !== null;
  };

  // O Boot antigo volta ao mesmo cartão do pedido novo; `null` quando já há um em preparo ou o motor não respondeu.
  const resumeBoot = async (bootId: string) => {
    if (!selected || boot.isRunning()) return null;
    lastProject.current = selected.projectId;
    return boot.resume(selected.projectId, bootId);
  };

  const openBoot = async (bootId: string) => {
    if (!selected || boot.isRunning()) return null;
    lastProject.current = selected.projectId;
    return boot.open(selected.projectId, bootId);
  };

  const chooseCapability = (capabilityId: string) => {
    if (boot.state.status !== 'ready') return;
    void boot.request({ projectId: lastProject.current ?? undefined, text: boot.state.text, capabilityId });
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

  const setupPending = countDone(setup) < SETUP_STEPS.length;
  // Quem pediu o guia (pelo botão Ajuda, por exemplo) o vê mesmo com tudo feito; sem escolha, ele só aparece enquanto falta passo.
  const setupVisible = setupGuide === 'shown' || (setupGuide !== 'hidden' && setupPending);
  const nextStep = setupVisible ? nextSetupStep(setup) : null;
  // Lista completa: sob pedido explícito, ou quando a pessoa pediu o guia pelo Ajuda.
  const showFullChecklist = setupVisible && (checklistOpen || setupGuide === 'shown');

  const heroMeta =
    setupVisible && setupPending ? `${countDone(setup)} de ${SETUP_STEPS.length} primeiros passos` : null;

  return (
    <div className={styles.page}>
      <div className={styles.main}>
        <Hero projectName={selected?.displayName ?? null} meta={heroMeta} />

        <ErrorReportingNotice />
        {error ? (
          <InlineNotice tone="danger" title="Não foi possível abrir o projeto">
            {error}
          </InlineNotice>
        ) : null}

        <div className={styles.focus}>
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
              onOpen={(route) =>
                navigate(route, { state: handoffState(boot.state.status === 'ready' ? boot.state.text : '') })
              }
              onChoose={chooseCapability}
              onDismiss={boot.dismiss}
            />
          ) : null}
          {bootApi && selected ? (
            <RecentBoots
              api={bootApi}
              projectId={selected.projectId}
              busy={boot.state.status === 'running'}
              refreshKey={boot.state.status === 'ready' ? boot.state.record.id : null}
              onResume={resumeBoot}
              onOpen={openBoot}
            />
          ) : null}
        </div>

        <CapabilityCards onPick={pickStarter} />
        <JourneyGrid
          journeys={journeysFor({ hasProject: selected !== null, hasRecents: recents.length > 0 })}
          onStartJourney={(journey) => void startJourney(journey)}
        />

        {setupPending && setupGuide === 'hidden' ? (
          <p className={styles.restore}>
            <Button variant="text" color="inherit" size="small" onClick={showSetup}>
              Mostrar os primeiros passos
            </Button>
          </p>
        ) : null}
      </div>

      {/* O que pede atenção ou ajuda a decidir o próximo passo: ao lado em janela larga, depois do pedido em janela estreita. */}
      <div className={styles.side}>
        {nextStep && !showFullChecklist ? (
          <NextStepCard
            step={nextStep}
            onPickProject={() => void pickAndConfigure()}
            onDismiss={dismissSetup}
            onShowAll={() => setChecklistOpen(true)}
          />
        ) : null}
        {showFullChecklist ? (
          <SetupChecklist status={setup} onPickProject={() => void pickAndConfigure()} onDismiss={dismissSetup} />
        ) : null}
        {engineReady ? <RecentActivity client={client} /> : null}
        <RecentShortcuts />
      </div>
    </div>
  );
}
