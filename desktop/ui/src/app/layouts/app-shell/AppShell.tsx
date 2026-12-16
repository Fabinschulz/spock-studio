import { useConnectionsAttention } from '@/features/connections-hub';
import { useAutoCleanupOnOpen } from '@/features/task-environments';
import { useIndexRefreshOnOpen } from '@/features/project';
import { useProjectSelectionContext } from '@/features/project-selection';
import { ACTIVITY_PANEL_ID, ActivityPanel, useRunActivity } from '@/features/runs';
import { OutputLog } from '@/features/settings';
import { AgentLauncherProvider, TerminalPanel, type AgentLaunch, type AgentRun } from '@/features/terminal';
import { ProjectFeed } from '@/features/timeline';
import { tauriEngineClient } from '@/shared/api';
import { pathTo } from '@/shared/routing';
import { cn } from '@/shared/utils';
import { Container, PageTabsProvider, PageTrailProvider, Splitter } from '@/shared/components';
import {
  ContentAreaProvider,
  useEngineBusy,
  useEngineStatus,
  useRevealReadOnlyFocus,
  useScrollToTop
} from '@/shared/hooks';
import { AppIcon } from '@/shared/components';
import { Button, LoadingBar, Tooltip } from '@mariliz/ui-kit';
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { useLocation, useNavigate } from 'react-router';
import { ActivityBar } from './ActivityBar';
import { ACTIVITY_TOGGLE_ID, AppHeader } from './AppHeader';
import { AREA_PANEL_ID, AreaPanel } from './AreaPanel';
import styles from './AppShell.module.scss';
import { BOTTOM_PANEL_ID, BottomPanel } from './bottom-panel/BottomPanel';
import { useBottomPanel, type PanelTab } from './bottom-panel/use-bottom-panel';
import { CommandPalette } from './command-palette/CommandPalette';
import { useCommandPalette } from './command-palette/use-command-palette';
import { areaOf, describeConnectionAttention, describeReviewCount, describeRunActivity, layoutOf } from './navigation';
import { HelpSheet } from './help/HelpSheet';
import { ShortcutSheet } from './shortcuts/ShortcutSheet';
import { useShortcuts } from './shortcuts/use-shortcuts';
import { ReturnBar } from './ReturnBar';
import { StatusBar } from './StatusBar';
import { tabSetOf, trailOf } from './trail';
import { ACTIVITY_WIDTH, maxActivityWidth, useActivityPanel } from './use-activity-panel';
import { useNavigation } from './use-navigation';
import { useRail } from './use-rail';

const MAIN_CONTENT_ID = 'conteudo';

export function AppShell({ children }: { children: ReactNode }) {
  const main = useRef<HTMLElement>(null);
  const engine = useEngineStatus();
  const working = useEngineBusy();
  useRevealReadOnlyFocus();
  const { pathname } = useLocation();
  const navigate = useNavigate();
  const { selected } = useProjectSelectionContext();
  const navigation = useNavigation();
  const routeArea = useMemo(() => areaOf(pathname), [pathname]);
  // O painel mostra as telas que os perfis veem; a rota continua sendo da área inteira, aberta por onde a pessoa vier.
  const area = useMemo(() => (routeArea ? navigation.shown(routeArea) : null), [navigation, routeArea]);
  const trail = useMemo(() => trailOf(pathname), [pathname]);
  const tabs = useMemo(() => tabSetOf(pathname), [pathname]);
  const layout = layoutOf(pathname);
  const palette = useCommandPalette();
  const rail = useRail(pathname);
  const panel = useBottomPanel();
  const activity = useActivityPanel();
  const [sheetOpen, setSheetOpen] = useState(false);
  const showSheet = useCallback(() => setSheetOpen(true), []);
  const hideSheet = useCallback(() => setSheetOpen(false), []);
  const [helpOpen, setHelpOpen] = useState(false);
  const hideHelp = useCallback(() => setHelpOpen(false), []);
  const showSetupGuide = () => {
    setHelpOpen(false);
    navigate(pathTo('onboarding'));
  };
  const showShortcutsFromHelp = () => {
    setHelpOpen(false);
    setSheetOpen(true);
  };
  const hasPanel = area !== null && area.items.length > 0;
  const areaId = area?.id ?? null;
  const previousArea = useRef<string | null>(null);
  // Trocar de domínio com o painel fechado reabre a lista de telas nesta visita (sem gravar preferência).
  useEffect(() => {
    if (hasPanel && previousArea.current !== null && previousArea.current !== areaId) rail.ensureOpen();
    previousArea.current = areaId;
    // eslint-disable-next-line react-hooks/exhaustive-deps -- só a troca de área
  }, [areaId, hasPanel]);

  // Fechar com o foco dentro do painel devolve o foco a quem o abre, em vez de deixá-lo sumir com o painel.
  const closeActivity = () => {
    if (document.getElementById(ACTIVITY_PANEL_ID)?.contains(document.activeElement))
      document.getElementById(ACTIVITY_TOGGLE_ID)?.focus();
    activity.hide();
  };
  const toggleActivity = () => (activity.open ? closeActivity() : activity.show());

  // O terminal fica com o Tab (o shell completa comandos com ele): fechar o painel é a saída pelo teclado, e o foco
  // volta ao conteúdo em vez de sumir com o painel.
  const closePanel = () => {
    if (document.getElementById(BOTTOM_PANEL_ID)?.contains(document.activeElement)) main.current?.focus();
    panel.close();
  };

  // Pedir o terminal (atalho ou botão) leva o foco para ele; o painel que reabre sozinho ao iniciar, não.
  const [terminalRequests, setTerminalRequests] = useState(0);
  const openTerminal = () => {
    panel.show('terminal');
    setTerminalRequests((value) => value + 1);
  };
  // Abrir o agente de uma tarefa substitui o terminal que estava aberto: o pedido vale só para o projeto aberto agora.
  const [agentRun, setAgentRun] = useState<AgentRun | null>(null);
  const recentId = selected?.recentId ?? null;
  const showPanel = panel.show;
  const agentLauncher = useMemo(
    () =>
      engine.hosted && recentId !== null
        ? {
            launch: (launch: AgentLaunch) => {
              setAgentRun((current) => ({ id: (current?.id ?? 0) + 1, recentId, launch }));
              showPanel('terminal');
              setTerminalRequests((value) => value + 1);
            }
          }
        : null,
    [engine.hosted, recentId, showPanel]
  );
  const togglePanelTab = (tab: PanelTab) => {
    if (tab === 'terminal' && !(panel.open && panel.tab === 'terminal')) openTerminal();
    else panel.toggleTab(tab);
  };

  // Os mesmos gestos servem ao teclado e à paleta de comandos.
  const shellActions = {
    rail: hasPanel ? rail.toggle : undefined,
    activity: toggleActivity,
    terminal: openTerminal,
    shortcuts: () => setSheetOpen((value) => !value)
  };
  useShortcuts({
    ...shellActions,
    palette: palette.toggle,
    panel: () => {
      if (panel.open) closePanel();
      else panel.show(panel.tab);
    }
  });
  // Ao trocar de tela o indicador relê: uma aprovação pode ter chegado enquanto a pessoa olhava outra coisa.
  const runActivity = useRunActivity(tauriEngineClient, engine.status === 'ready', pathname);
  const connectionsAttention = useConnectionsAttention(tauriEngineClient, engine.hosted && engine.status === 'ready');
  useIndexRefreshOnOpen(
    tauriEngineClient,
    engine.hosted && engine.status === 'ready' ? (selected?.projectId ?? null) : null
  );
  // A limpeza automática de ambientes abandonados: desligada de partida, o motor só age se a pessoa a ligou e no máximo uma vez por dia.
  useAutoCleanupOnOpen(tauriEngineClient, engine.hosted && engine.status === 'ready');

  // Trocar de tela começa no topo e leva o foco para o conteúdo: o <main> é quem rola, e o foco não pode ficar num
  // item de menu que já não representa o que está na tela.
  useScrollToTop(pathname, { focus: true, container: main });

  const runNotice = describeRunActivity(runActivity);
  // A mesma leitura do indicador de execuções: a Central "Para revisar" e a faixa de andamento não ganham outro ciclo.
  const reviewCount = runActivity?.awaitingApproval ?? 0;
  const runningCount = runActivity?.running ?? 0;

  return (
    <div className={styles.shell}>
      <Button variant="outlined" color="inherit" className={styles.skip} onClick={() => main.current?.focus()}>
        Ir para o conteúdo
      </Button>

      <AppHeader
        hosted={engine.hosted}
        onSearch={palette.show}
        onHelp={() => setHelpOpen(true)}
        activity={{ open: activity.open, onToggle: toggleActivity, notice: runNotice }}
      />

      <div className={styles.bar}>
        <ActivityBar
          areas={navigation.work}
          settings={navigation.settings}
          current={area?.id ?? null}
          notices={{ operations: runNotice, intelligence: describeConnectionAttention(connectionsAttention) }}
        />
        {hasPanel ? (
          <Tooltip title={rail.collapsed ? 'Mostrar menu' : 'Esconder menu'} placement="right" enterDelay={250}>
            <Button
              variant="text"
              color="inherit"
              className={cn(styles.area, styles.railToggle)}
              aria-label={rail.collapsed ? 'Mostrar menu' : 'Esconder menu'}
              aria-expanded={!rail.collapsed}
              aria-controls={rail.collapsed ? undefined : AREA_PANEL_ID}
              onClick={rail.toggle}
            >
              <span className={styles.areaIcon} aria-hidden="true">
                <AppIcon name={rail.collapsed ? 'railOpen' : 'railClose'} />
              </span>
            </Button>
          </Tooltip>
        ) : null}
      </div>

      {hasPanel && area && !rail.collapsed ? (
        <AreaPanel
          area={area}
          badges={{
            runs: runNotice,
            review: describeReviewCount(reviewCount),
            'connections-hub': describeConnectionAttention(connectionsAttention)
          }}
          overlay={rail.overlay}
          onDismiss={rail.dismiss}
        />
      ) : null}

      <div className={styles.column}>
        {working ? <LoadingBar className={styles.workBar} aria-hidden="true" data-testid="engine-working" /> : null}
        <ReturnBar />
        <main id={MAIN_CONTENT_ID} ref={main} tabIndex={-1} className={styles.main}>
          <ContentAreaProvider value={main}>
            <PageTrailProvider value={trail}>
              <PageTabsProvider value={tabs}>
                <AgentLauncherProvider value={agentLauncher}>
                  <Container variant={layout === 'workspace' ? 'fill' : 'page'}>{children}</Container>
                </AgentLauncherProvider>
              </PageTabsProvider>
            </PageTrailProvider>
          </ContentAreaProvider>
        </main>
        <BottomPanel
          open={panel.open}
          tab={panel.tab}
          height={panel.height}
          onSelectTab={panel.selectTab}
          onResize={panel.resize}
          onClose={closePanel}
          terminal={
            <TerminalPanel
              hosted={engine.hosted}
              focusRequest={terminalRequests}
              agentRun={agentRun}
              onAgentRunConsumed={() => setAgentRun(null)}
            />
          }
          output={<OutputLog hosted={engine.hosted} active={panel.open && panel.tab === 'output'} />}
        />
      </div>

      {activity.open ? (
        <div className={styles.activitySlot} style={{ width: activity.width }}>
          <Splitter
            orientation="vertical"
            label="Largura do painel de atividade"
            size={activity.width}
            min={ACTIVITY_WIDTH.min}
            max={maxActivityWidth(window.innerWidth)}
            step={ACTIVITY_WIDTH.step}
            onResize={activity.resize}
          />
          <ActivityPanel
            client={tauriEngineClient}
            hosted={engine.hosted}
            ready={engine.status === 'ready'}
            focusRequest={activity.focusRequest}
            onClose={closeActivity}
            projectFeed={<ProjectFeed client={tauriEngineClient} project={selected} />}
            className={styles.activityPanel}
          />
        </div>
      ) : null}

      <StatusBar
        engine={engine}
        panel={panel}
        engineWorking={working}
        connectionsAttention={connectionsAttention}
        reviewCount={reviewCount}
        runningCount={runningCount}
        onPanelTab={togglePanelTab}
        onShortcuts={showSheet}
      />

      <CommandPalette
        open={palette.open}
        onClose={palette.hide}
        onShellAction={(action) => shellActions[action]?.()}
        client={tauriEngineClient}
      />
      <HelpSheet
        open={helpOpen}
        onClose={hideHelp}
        onShowSetup={showSetupGuide}
        onShowShortcuts={showShortcutsFromHelp}
      />
      <ShortcutSheet open={sheetOpen} onClose={hideSheet} />
    </div>
  );
}
