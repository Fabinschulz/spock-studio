import { useEffect, useState } from 'react';

/**
 * A altura do elemento, acompanhando quando ela muda (uma barra que quebra de linha, um chip a mais). Devolve a ref de callback e a
 * altura em px. Sem `ResizeObserver` (jsdom) a altura fica 0.
 */
export function useElementHeight() {
  const [element, setElement] = useState<HTMLElement | null>(null);
  const [height, setHeight] = useState(0);

  useEffect(() => {
    if (!element || typeof ResizeObserver === 'undefined') return;
    const observer = new ResizeObserver(() => setHeight(element.getBoundingClientRect().height));
    observer.observe(element);
    return () => observer.disconnect();
  }, [element]);

  return [setElement, height] as const;
}
