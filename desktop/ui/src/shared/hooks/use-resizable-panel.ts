import { readPreference, writePreference } from '@/shared/utils';
import { useCallback, useEffect, useState } from 'react';

export interface ResizablePanelOptions {
  /** Nome da preferência: o tamanho e o recolhido ficam em `spock.panel.<key>` e valem para a próxima abertura. */
  key: string;
  min: number;
  initial: number;
  /** O painel nunca toma mais que esta fração da janela: a área de trabalho continua à vista. */
  maxFraction?: number;
}

const COLLAPSED = 'collapsed';
const EXPANDED = 'expanded';

export function clampPanelSize(size: number, min: number, windowWidth: number, maxFraction: number): number {
  const max = Math.max(min, Math.round(windowWidth * maxFraction));
  return Math.min(Math.max(Math.round(size), min), max);
}

/** Largura e recolhimento de um painel lateral, lembrados entre aberturas. Quem arrasta passa por `resize`, que limita. */
export function useResizablePanel({ key, min, initial, maxFraction = 0.5 }: ResizablePanelOptions) {
  const sizeKey = `spock.panel.${key}.size`;
  const stateKey = `spock.panel.${key}.state`;
  const [size, setSize] = useState(() => {
    const stored = Number(readPreference(sizeKey));
    return Number.isFinite(stored) && stored > 0
      ? clampPanelSize(stored, min, window.innerWidth, maxFraction)
      : initial;
  });
  const [collapsed, setCollapsed] = useState(() => readPreference(stateKey) === COLLAPSED);

  const resize = useCallback(
    (next: number) => setSize(clampPanelSize(next, min, window.innerWidth, maxFraction)),
    [min, maxFraction]
  );
  const toggle = useCallback(() => setCollapsed((value) => !value), []);

  useEffect(() => writePreference(sizeKey, String(size)), [sizeKey, size]);
  useEffect(() => writePreference(stateKey, collapsed ? COLLAPSED : EXPANDED), [stateKey, collapsed]);

  return {
    size,
    max: Math.max(min, Math.round(window.innerWidth * maxFraction)),
    collapsed,
    resize,
    toggle,
    setCollapsed
  };
}
