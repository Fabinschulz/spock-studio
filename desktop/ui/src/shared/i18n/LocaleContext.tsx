import { createContext, useCallback, useContext, useMemo, useState, type ReactNode } from 'react';

import { catalogs, format, lookup } from './catalog';
import {
  readAgentsLocale,
  readUiLocale,
  writeAgentsLocale,
  writeUiLocale
} from './locale-store';
import type { UiLocale } from './types';

type LocaleApi = {
  locale: UiLocale;
  agentsLocale: UiLocale;
  setLocale: (locale: UiLocale) => void;
  setAgentsLocale: (locale: UiLocale) => void;
  t: (key: string, vars?: Record<string, string | number>) => string;
};

const LocaleContext = createContext<LocaleApi | null>(null);

export function LocaleProvider({ children }: { children: ReactNode }) {
  const [locale, setLocaleState] = useState<UiLocale>(() => readUiLocale());
  const [agentsLocale, setAgentsLocaleState] = useState<UiLocale>(() => readAgentsLocale());

  const setLocale = useCallback((next: UiLocale) => {
    writeUiLocale(next);
    setLocaleState(next);
    document.documentElement.lang = next;
  }, []);

  const setAgentsLocale = useCallback((next: UiLocale) => {
    writeAgentsLocale(next);
    setAgentsLocaleState(next);
  }, []);

  const t = useCallback(
    (key: string, vars?: Record<string, string | number>) => {
      const text = lookup(catalogs[locale], key) ?? lookup(catalogs['pt-BR'], key) ?? key;
      return format(text, vars);
    },
    [locale]
  );

  const value = useMemo(
    () => ({ locale, agentsLocale, setLocale, setAgentsLocale, t }),
    [locale, agentsLocale, setLocale, setAgentsLocale, t]
  );

  return <LocaleContext.Provider value={value}>{children}</LocaleContext.Provider>;
}

export function useLocale(): LocaleApi {
  const ctx = useContext(LocaleContext);
  if (!ctx) throw new Error('useLocale precisa de LocaleProvider.');
  return ctx;
}
