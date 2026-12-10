import { ErrorState, SuccessState } from '@/shared/components';
import { useEffect, useRef } from 'react';

/**
 * Leva o aviso à altura do olhar quando ele nasce fora da faixa central da janela (colado na borda ou abaixo da dobra).
 * Quem já o vê, bem posicionado, não tem a tela movida.
 */
export function revealAtEyeLevel(element: HTMLElement | null) {
  if (!element || typeof element.scrollIntoView !== 'function') return;
  const { top, bottom } = element.getBoundingClientRect();
  const height = window.innerHeight;
  if (top >= height * 0.12 && bottom <= height * 0.7) return;
  element.scrollIntoView({ block: 'center', behavior: 'smooth' });
}

/**
 * O resultado de uma ação, no topo da área onde ela aconteceu. Quem clica num botão do fim da página raramente rola para
 * ver o que houve: a mensagem sobe até o olhar sempre que muda, em vez de ficar abaixo da dobra.
 */
export function Feedback({ kind, children }: { kind: 'success' | 'error'; children: string }) {
  const anchor = useRef<HTMLDivElement>(null);
  useEffect(() => revealAtEyeLevel(anchor.current), [children]);

  return (
    <div ref={anchor}>
      {kind === 'error' ? <ErrorState>{children}</ErrorState> : <SuccessState>{children}</SuccessState>}
    </div>
  );
}
