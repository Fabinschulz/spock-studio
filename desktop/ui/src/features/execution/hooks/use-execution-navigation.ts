import { useCallback, useEffect, useRef, useState } from 'react';

import { HANDOFF_ANCHOR } from '../domain/execution-anchors';
import type { ExecutionTab } from '../domain/execution-layout';

export function goToSection(id: string) {
  const target = document.getElementById(id);
  target?.scrollIntoView?.({ block: 'start' });
  target?.focus({ preventScroll: true });
}

/** A entrega ao agente abre uma vez e rola até ela: quem a pediu quer ver o que apareceu. */
export function useHandoffOpen() {
  const [open, setOpen] = useState(false);
  useEffect(() => {
    if (open) goToSection(HANDOFF_ANCHOR);
  }, [open]);
  return [open, setOpen] as const;
}

/**
 * A aba aberta. Os destinos do painel de cima moram no Resumo: quem pede um deles de outra aba troca de aba e só então rola
 * até lá.
 */
export function useExecutionTabs() {
  const [tab, setTab] = useState<ExecutionTab>('summary');
  const pendingAnchor = useRef<string | null>(null);
  useEffect(() => {
    if (tab !== 'summary' || pendingAnchor.current === null) return;
    goToSection(pendingAnchor.current);
    pendingAnchor.current = null;
  }, [tab]);

  const goToSummary = useCallback(
    (anchor: string) => {
      if (tab === 'summary') return goToSection(anchor);
      pendingAnchor.current = anchor;
      setTab('summary');
    },
    [tab]
  );

  return { tab, setTab, goToSummary };
}
