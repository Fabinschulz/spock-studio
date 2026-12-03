import { ThinkingIndicator } from '@/shared/components';
import { app } from '@/shared/config/app';
import type { AiRuntimeStatus, EngineStatus as Status } from '@/shared/hooks';
import { cn } from '@/shared/utils';

import styles from './AppShell.module.scss';
import { BOTTOM_PANEL_ID } from './bottom-panel/BottomPanel';
import { PANEL_TABS, type PanelTab } from './bottom-panel/use-bottom-panel';
import { ConnectionsAttention } from './ConnectionsAttention';
import { EngineStatus } from './EngineStatus';
import { ReviewAttention } from './ReviewAttention';
import { RunningAttention } from './RunningAttention';
import { shortcutLabel } from './shortcuts/shortcuts';

interface StatusBarProps {
  engine: { status: Status; hosted: boolean; aiRuntime?: AiRuntimeStatus };
  panel: { open: boolean; tab: PanelTab };
  /** Pedidos ao motor em andamento (HTTP): presença sem bloquear a tela. */
  engineWorking?: boolean;
  /** Quantas conexões precisam de atenção; 0 não mostra nada. */
  connectionsAttention: number;
  /** Quantas execuções esperam aprovação; 0 não mostra nada. */
  reviewCount: number;
  /** Quantas execuções estão em andamento; 0 não mostra nada. */
  runningCount: number;
  onPanelTab: (tab: PanelTab) => void;
  onShortcuts: () => void;
}

/** O estado do motor, os avisos do que espera a pessoa, os atalhos para o painel inferior e a versão: o que ela consulta sem sair da tela. */
export function StatusBar({
  engine,
  panel,
  engineWorking = false,
  connectionsAttention,
  reviewCount,
  runningCount,
  onPanelTab,
  onShortcuts
}: StatusBarProps) {
  const showEnginePulse = engineWorking && runningCount < 1;

  return (
    <footer className={styles.statusbar}>
      <div className={styles.statusLead}>
        <EngineStatus {...engine} />
        {showEnginePulse ? (
          <ThinkingIndicator density="compact" phase="thinking" label="Motor a trabalhar" />
        ) : null}
      </div>
      <div className={styles.statusActions}>
        <ReviewAttention count={reviewCount} />
        <RunningAttention count={runningCount} />
        <ConnectionsAttention count={connectionsAttention} />
        {PANEL_TABS.map(({ id: tab, label }) => {
          const showing = panel.open && panel.tab === tab;
          return (
            <button
              key={tab}
              type="button"
              className={cn(styles.statusButton, showing && styles.statusButtonActive)}
              aria-expanded={showing}
              aria-controls={showing ? BOTTOM_PANEL_ID : undefined}
              onClick={() => onPanelTab(tab)}
            >
              {label}
            </button>
          );
        })}
        <button
          type="button"
          className={styles.statusButton}
          aria-label={`Atalhos de teclado (${shortcutLabel('shortcuts')})`}
          onClick={onShortcuts}
        >
          Atalhos
        </button>
        <p className={styles.version}>
          <span className="visually-hidden">Versão </span>v{app.version}
        </p>
      </div>
    </footer>
  );
}
