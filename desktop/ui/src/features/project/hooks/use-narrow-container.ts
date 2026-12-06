import { useEffect, useState } from 'react';

/**
 * Se o elemento está mais estreito que `thresholdRem`, medido como a container query do CSS mede (a largura do conteúdo). Devolve a
 * ref de callback a pôr no elemento e o resultado. Sem `ResizeObserver` (jsdom) responde que não está estreito: vale o layout largo.
 */
export function useNarrowContainer(thresholdRem: number) {
  const [element, setElement] = useState<HTMLElement | null>(null);
  const [narrow, setNarrow] = useState(false);

  useEffect(() => {
    if (!element || typeof ResizeObserver === 'undefined') return;
    const rem = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
    const observer = new ResizeObserver(([entry]) => {
      if (entry) setNarrow(entry.contentRect.width < thresholdRem * rem);
    });
    observer.observe(element);
    return () => observer.disconnect();
  }, [element, thresholdRem]);

  return [setElement, narrow] as const;
}
