import { useEffect } from 'react';

/**
 * O WebView (Chromium) não rola até um campo somente leitura que recebe o foco: ele só revela o cursor, e um campo que não
 * se edita não tem cursor. O prompt que se copia para o agente (Da ideia ao projeto, Infraestrutura, Arquitetura,
 * Modernização) ficava focado e fora da tela, e quem navega por Tab não via onde estava (WCAG 2.4.7 e 2.4.11).
 */
export function useRevealReadOnlyFocus() {
  useEffect(() => {
    const reveal = (event: FocusEvent) => {
      const target = event.target;
      if ((target instanceof HTMLTextAreaElement || target instanceof HTMLInputElement) && target.readOnly)
        target.scrollIntoView({ block: 'nearest', inline: 'nearest' });
    };
    document.addEventListener('focusin', reveal);
    return () => document.removeEventListener('focusin', reveal);
  }, []);
}
