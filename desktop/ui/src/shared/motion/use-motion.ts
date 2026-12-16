import { useLayoutEffect, useRef, type DependencyList, type RefObject } from 'react';

import { ALLOW_MOTION, canAnimate, gsap } from './motion';

/**
 * Roda animações GSAP presas a um elemento e ao ciclo de vida do React. Tudo o que `setup` criar (tweens, timelines,
 * listeners do GSAP) fica no contexto do `matchMedia` e é desfeito quando o componente sai, quando as dependências mudam ou
 * quando a pessoa passa a preferir movimento reduzido: nada vaza e o estado inicial do elemento volta.
 *
 * Os seletores em texto dentro de `setup` valem só dentro de `scope`. O que o GSAP não rastreia sozinho (um ouvinte do
 * `gsap.ticker`, um observador) sai pela função que `setup` devolver.
 */
export function useMotion(
  scope: RefObject<HTMLElement | null>,
  setup: (context: gsap.Context) => void | (() => void),
  deps: DependencyList = []
): void {
  // A função mais recente, sem pôr a função nas dependências: quem chama decide quando reanimar.
  const latest = useRef(setup);
  useLayoutEffect(() => {
    latest.current = setup;
  });

  useLayoutEffect(() => {
    const element = scope.current;
    if (!element || !canAnimate()) return;
    const media = gsap.matchMedia(element);
    media.add(ALLOW_MOTION, (context) => latest.current(context));
    return () => media.revert();
    // eslint-disable-next-line react-hooks/exhaustive-deps -- as dependências são as de quem chama
  }, deps);
}
