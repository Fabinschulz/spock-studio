import { createContext, useContext, useMemo, useState, type ReactNode } from 'react';
import { isTauriRuntime, tauriProjectPicker } from '../domain/tauri-project-picker';
import type { ProjectPickerPort, RecentChange, RecentProject, SelectedProject } from '../domain/types';
import { useProjectSelection } from '../hooks/use-project-selection';

const HOST_UNAVAILABLE = 'Disponível apenas no aplicativo desktop.';

export interface ProjectSelectionValue {
  selected: SelectedProject | null;
  /** O último projeto ainda está sendo reaberto: `selected` nulo agora não quer dizer que a pessoa está sem projeto. */
  restoring: boolean;
  busy: boolean;
  error: string | null;
  /** A pessoa fechou o diálogo sem escolher. Volta a falso na próxima tentativa. */
  cancelled: boolean;
  /** `null` se a pessoa cancelou ou houve erro. */
  pick: () => Promise<SelectedProject | null>;
  recents: RecentProject[];
  openRecent: (id: string) => Promise<SelectedProject | null>;
  /** Tira o projeto só da lista de recentes; a pasta e os dados dele não mudam. Recusado, o projeto volta à lista. */
  forgetRecent: (id: string) => Promise<RecentChange>;
  /** Desfaz `forgetRecent`; recusado quando já não há o que desfazer. */
  restoreRecent: (id: string) => Promise<RecentChange>;
  unavailableReason?: string;
  /** O seletor do topo: outra tela pode abri-lo em vez de repetir a escolha de pasta e a lista de recentes. */
  switcherOpen: boolean;
  setSwitcherOpen: (open: boolean) => void;
}

const Context = createContext<ProjectSelectionValue | null>(null);

interface ProjectSelectionProviderProps {
  picker?: ProjectPickerPort;
  unavailableReason?: string;
  /** Só o aplicativo real liga isto. */
  restoreLast?: boolean;
  children: ReactNode;
}

export function ProjectSelectionProvider({
  picker,
  unavailableReason,
  restoreLast,
  children
}: ProjectSelectionProviderProps) {
  const reason = unavailableReason ?? (picker || isTauriRuntime() ? undefined : HOST_UNAVAILABLE);
  const { selected, restoring, busy, error, cancelled, recents, pick, openRecent, forgetRecent, restoreRecent } =
    useProjectSelection(picker ?? tauriProjectPicker, { restoreLast });
  const [switcherOpen, setSwitcherOpen] = useState(false);

  const value = useMemo<ProjectSelectionValue>(
    () => ({
      selected,
      restoring,
      busy,
      error,
      cancelled,
      recents,
      pick,
      openRecent,
      forgetRecent,
      restoreRecent,
      unavailableReason: reason,
      switcherOpen,
      setSwitcherOpen
    }),
    [
      selected,
      restoring,
      busy,
      error,
      cancelled,
      recents,
      pick,
      openRecent,
      forgetRecent,
      restoreRecent,
      reason,
      switcherOpen
    ]
  );
  return <Context.Provider value={value}>{children}</Context.Provider>;
}

export function useProjectSelectionContext(): ProjectSelectionValue {
  const value = useContext(Context);
  if (!value) throw new Error('useProjectSelectionContext precisa estar dentro de ProjectSelectionProvider.');
  return value;
}
