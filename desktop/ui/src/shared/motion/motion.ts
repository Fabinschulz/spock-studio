import { gsap } from 'gsap';

/**
 * Durações e curvas do movimento, espelhando `--duration-*` e `--ease` dos tokens: o GSAP trabalha em segundos e não lê
 * variável de CSS, então o espelho fica aqui, num lugar só.
 */
export const MOTION = {
  fast: 0.12,
  base: 0.22,
  slow: 0.36,
  ease: 'power3.out',
  /** A distância de uma entrada: perto o bastante para não chamar atenção, longe o bastante para dar direção. */
  rise: 8
} as const;

/** Só anima quem pode: sem `matchMedia` (testes, ambientes antigos) ou com movimento reduzido, nada se move. */
export const ALLOW_MOTION = '(prefers-reduced-motion: no-preference)';

export function canAnimate(): boolean {
  if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') return false;
  // O GSAP escuta a mudança da preferência; um `matchMedia` parcial (de teste) não deixa, e aí nada se move.
  const query = window.matchMedia(ALLOW_MOTION) as Partial<MediaQueryList> | undefined;
  return typeof query?.addEventListener === 'function' || typeof query?.addListener === 'function';
}

/** Para a animação disparada por um gesto (fora do `useMotion`): pergunta agora se pode. */
export function motionAllowed(): boolean {
  return canAnimate() && window.matchMedia(ALLOW_MOTION).matches;
}

/** Entrada discreta: aparece subindo um pouco. Opacidade e transform apenas, que não mexem no layout nem no texto. */
export function riseIn(targets: gsap.TweenTarget, vars: gsap.TweenVars = {}): gsap.core.Tween {
  return gsap.from(targets, {
    opacity: 0,
    y: MOTION.rise,
    duration: MOTION.base,
    ease: MOTION.ease,
    clearProps: 'opacity,transform',
    ...vars
  });
}

/** Vários elementos em sequência curta, como os cartões de uma escolha ou as mensagens de uma conversa que abre. */
export function staggerIn(targets: gsap.TweenTarget, vars: gsap.TweenVars = {}): gsap.core.Tween {
  return riseIn(targets, { stagger: 0.05, ...vars });
}

export { gsap };
