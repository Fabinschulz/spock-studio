import { useMediaQuery } from '@/shared/hooks';
import { useCallback, useEffect, useState } from 'react';
import { readPreference, writePreference } from '@/shared/utils';

const STORAGE_KEY = 'spock.rail';
const COLLAPSED = 'collapsed';
const EXPANDED = 'expanded';
// Abaixo de 864 px o painel não cabe ao lado do conteúdo; a janela inicial do aplicativo (900 px) ainda o mantém aberto.
const NARROW_WINDOW = '(max-width: 863.98px)';

/**
 * O painel da área (lista de telas ao lado da barra) começa recolhido no primeiro uso; a escolha vale na próxima
 * abertura. Na janela estreita também começa recolhido e, aberto, fica por cima do conteúdo só na tela pedida:
 * trocar de tela o fecha. Em desktop, `ensureOpen` reabre o painel sem apagar a preferência de quem prefere fechado.
 */
export function useRail(pathname: string) {
  const [chosenCollapsed, setChosenCollapsed] = useState(() => readPreference(STORAGE_KEY) !== EXPANDED);
  const [sessionOpen, setSessionOpen] = useState(false);
  const [peekAt, setPeekAt] = useState<string | null>(null);
  const narrow = useMediaQuery(NARROW_WINDOW);
  const peeking = narrow && peekAt === pathname;

  const toggle = useCallback(() => {
    if (narrow) setPeekAt((current) => (current === pathname ? null : pathname));
    else if (sessionOpen) setSessionOpen(false);
    else setChosenCollapsed((value) => !value);
  }, [narrow, pathname, sessionOpen]);
  const dismiss = useCallback(() => setPeekAt(null), []);
  const ensureOpen = useCallback(() => {
    if (narrow) setPeekAt(pathname);
    else if (chosenCollapsed) setSessionOpen(true);
  }, [narrow, pathname, chosenCollapsed]);

  useEffect(() => writePreference(STORAGE_KEY, chosenCollapsed ? COLLAPSED : EXPANDED), [chosenCollapsed]);

  const collapsed = narrow ? !peeking : chosenCollapsed && !sessionOpen;
  return { collapsed, overlay: peeking, toggle, dismiss, ensureOpen };
}
