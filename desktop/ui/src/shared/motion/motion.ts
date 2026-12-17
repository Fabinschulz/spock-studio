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

/**
 * O teto de uma transição: nenhuma animação atrasa a leitura por mais que isso (segundos). Os helpers de baixo respeitam
 * o teto mesmo com muitos alvos, encurtando o intervalo entre eles em vez de alongar o conjunto.
 */
export const MAX_TRANSITION = 0.4;

/** O intervalo entre alvos de uma sequência, de modo que a sequência inteira (com a duração de cada um) caiba no teto. */
export function staggerFor(count: number, duration: number = MOTION.base, preferred = 0.05): number {
  if (count <= 1) return 0;
  const room = Math.max(0, MAX_TRANSITION - duration);
  return Math.min(preferred, room / (count - 1));
}

/**
 * Mudança de estado no lugar: o texto ou o selo que mudou reacende por um instante, de um tom mais claro para o final.
 * Começa em 0,35 e não em 0 de propósito: o conteúdo nunca some, então não pisca.
 */
export function changeIn(targets: gsap.TweenTarget, vars: gsap.TweenVars = {}): gsap.core.Tween | null {
  if (!motionAllowed()) return null;
  return gsap.from(targets, {
    opacity: 0.35,
    y: 3,
    duration: MOTION.base,
    ease: MOTION.ease,
    clearProps: 'opacity,transform',
    ...vars
  });
}

/** Algo que acabou de entrar na lista (um passo, uma leitura): sobe um pouco e aparece, em sequência curta. */
export function arriveIn(targets: gsap.TweenTarget, vars: gsap.TweenVars = {}): gsap.core.Tween | null {
  if (!motionAllowed()) return null;
  const count = gsap.utils.toArray(targets).length;
  return riseIn(targets, { y: 6, duration: MOTION.base, stagger: staggerFor(count), ...vars });
}

/** Um marcador que mudou de estado (um passo que terminou): cresce de um tamanho menor até o final, uma vez. */
export function markIn(targets: gsap.TweenTarget, vars: gsap.TweenVars = {}): gsap.core.Tween | null {
  if (!motionAllowed()) return null;
  return gsap.from(targets, {
    scale: 0.6,
    duration: MOTION.base,
    ease: 'back.out(2)',
    clearProps: 'transform',
    ...vars
  });
}

/**
 * Um aviso novo: entra de cima, devagar o bastante para ser notado e uma vez só. Sem pulsar nem repetir: quem precisa de
 * atenção contínua tem o próprio texto, não o movimento.
 */
export function noticeIn(targets: gsap.TweenTarget, vars: gsap.TweenVars = {}): gsap.core.Tween | null {
  if (!motionAllowed()) return null;
  return gsap.from(targets, {
    opacity: 0,
    y: -MOTION.rise,
    scale: 0.985,
    duration: MOTION.slow,
    ease: MOTION.ease,
    clearProps: 'opacity,transform',
    ...vars
  });
}

/** O resultado que chegou, em cartões: entram um a um, e a sequência toda cabe no teto. */
export function revealCards(targets: gsap.TweenTarget, vars: gsap.TweenVars = {}): gsap.core.Tween | null {
  if (!motionAllowed()) return null;
  const count = gsap.utils.toArray(targets).length;
  const duration = MOTION.base;
  return riseIn(targets, { duration, stagger: staggerFor(count, duration, 0.07), ...vars });
}

/** A conclusão de um juiz (ou de qualquer veredito): o selo assenta, de um pouco maior até o tamanho final, uma vez. */
export function concludeIn(targets: gsap.TweenTarget, vars: gsap.TweenVars = {}): gsap.core.Tween | null {
  if (!motionAllowed()) return null;
  return gsap.from(targets, {
    opacity: 0,
    scale: 1.06,
    duration: MOTION.base,
    ease: MOTION.ease,
    clearProps: 'opacity,transform',
    ...vars
  });
}

/**
 * Um quadro só a cada `1000 / maxFps` ms: devolve quanto tempo passou desde o último quadro desenhado, ou `null` enquanto
 * ainda é cedo. Sem teto (`maxFps` ≤ 0) todo quadro passa.
 */
export function createFrameGate(maxFps: number): (deltaMs: number) => number | null {
  const interval = maxFps > 0 ? 1000 / maxFps : 0;
  let elapsed = 0;
  return (deltaMs) => {
    elapsed += deltaMs;
    if (elapsed < interval) return null;
    const passed = elapsed;
    elapsed = 0;
    return passed;
  };
}

/**
 * Liga um ouvinte ao relógio do GSAP só enquanto a aba está à vista: aba escondida não gasta CPU com ambiente. Devolve a
 * função que desliga tudo, para o cleanup de quem chamou.
 */
export function tickWhileVisible(tick: gsap.TickerCallback): () => void {
  let attached = false;
  const sync = () => {
    const shouldRun = typeof document === 'undefined' || !document.hidden;
    if (shouldRun && !attached) {
      gsap.ticker.add(tick);
      attached = true;
    } else if (!shouldRun && attached) {
      gsap.ticker.remove(tick);
      attached = false;
    }
  };
  sync();
  document.addEventListener('visibilitychange', sync);
  return () => {
    document.removeEventListener('visibilitychange', sync);
    if (attached) gsap.ticker.remove(tick);
    attached = false;
  };
}

export { gsap };
