import { Provider } from '@mariliz/ui-kit';
import { createContext, useContext, useLayoutEffect, useState, type ReactNode } from 'react';

import { readAppearance, writeAppearance, type Appearance } from '@/shared/utils';

import { lightTheme, theme } from './theme';

interface AppearanceValue {
  appearance: Appearance;
  setAppearance: (appearance: Appearance) => void;
}

const AppearanceContext = createContext<AppearanceValue | null>(null);

/** Aplica o tema escolhido neste computador: tokens via `data-theme` e a paleta do kit. O padrão é escuro. */
export function AppearanceProvider({ children }: { children: ReactNode }) {
  const [appearance, setAppearanceState] = useState(readAppearance);

  useLayoutEffect(() => {
    document.documentElement.dataset.theme = appearance;
  }, [appearance]);

  const setAppearance = (next: Appearance) => {
    writeAppearance(next);
    setAppearanceState(next);
  };

  return (
    <AppearanceContext.Provider value={{ appearance, setAppearance }}>
      <Provider theme={appearance === 'light' ? lightTheme : theme} cssBaseline={false}>
        {children}
      </Provider>
    </AppearanceContext.Provider>
  );
}

export function useAppearance(): AppearanceValue {
  const value = useContext(AppearanceContext);
  if (!value) throw new Error('useAppearance precisa do AppProviders.');
  return value;
}
