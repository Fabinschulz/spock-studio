import { useEffect, useRef, useSyncExternalStore, type DependencyList, type RefObject } from 'react';

import { ALLOW_MOTION, canAnimate, concludeIn, revealCards } from './motion';
import { useMotion } from './use-motion';

/**
 * Os ganchos de movimento com um motivo cada: avisar que algo mudou, que algo chegou ou que um resultado ficou pronto.
 * Todos passam por `useMotion`, então o que criam é desfeito quando o componente sai, quando a chave muda e quando a pessoa
 * passa a preferir movimento reduzido. Nenhum anima na montagem: o que já estava lá fica no lugar.
 */

function subscribeToMotionPreference(onChange: () => void): () => void {
  if (!canAnimate()) return () => undefined;
  const query = window.matchMedia(ALLOW_MOTION);
  query.addEventListener?.('change', onChange);
  return () => query.removeEventListener?.('change', onChange);
}

/**
 * Se o movimento está liberado agora, e acompanha a preferência da pessoa ao longo do uso. Para decidir o que renderizar
 * (um fundo que nem existe com movimento reduzido); quem só anima usa `useMotion`.
 */
export function useMotionAllowed(): boolean {
  return useSyncExternalStore(
    subscribeToMotionPreference,
    () => canAnimate() && window.matchMedia(ALLOW_MOTION).matches,
    () => false
  );
}

/**
 * Anima quando `key` muda (o estado de um selo, a fase de um processo), nunca na montagem. `setup` roda dentro do contexto
 * do `useMotion`: o que criar é revertido na próxima mudança e no cleanup.
 */
export function useChangeMotion(
  scope: RefObject<HTMLElement | null>,
  key: unknown,
  setup: (context: gsap.Context) => void | (() => void)
): void {
  // O valor da última mudança já animada; só é atualizado depois do efeito do movimento, que compara com o anterior.
  const seen = useRef(key);
  useMotion(
    scope,
    (context) => {
      if (Object.is(seen.current, key)) return;
      return setup(context);
    },
    [key]
  );
  useEffect(() => {
    seen.current = key;
  }, [key]);
}

/** O atributo que liga um elemento da lista à chave do item, para `useArrivals` saber quem chegou. */
export const MOTION_KEY = 'data-motion-key';

/**
 * Anima só os itens que chegaram depois da montagem: `keys` são as chaves dos itens da lista agora, e os elementos de
 * `selector` (dentro de `scope`) cujo `data-motion-key` é de uma chave nova vão para `animate`. O que já estava na lista, e o
 * que apenas trocou de lugar, não se mexe. Chega e some na mesma vez (um item trocado por outro): só o novo anima.
 */
export function useArrivals(
  scope: RefObject<HTMLElement | null>,
  selector: string,
  keys: readonly string[],
  animate: (arrived: Element[]) => void
): void {
  const known = useRef(new Set(keys));
  const signature = keys.join('\u0000');
  useMotion(scope, () => {
    const fresh = new Set(keys.filter((key) => !known.current.has(key)));
    if (fresh.size === 0) return;
    const all = Array.from(scope.current?.querySelectorAll(selector) ?? []);
    const arrived = all.filter((element) => fresh.has(element.getAttribute(MOTION_KEY) ?? ''));
    if (arrived.length > 0) animate(arrived);
  }, [signature]);
  useEffect(() => {
    known.current = new Set(keys);
    // eslint-disable-next-line react-hooks/exhaustive-deps -- `signature` resume `keys`
  }, [signature]);
}

export interface ResultRevealTargets {
  /** Os cartões do resultado, que entram em sequência. */
  cards?: string;
  /** Os selos de conclusão (o veredito de cada juiz), que assentam depois dos cartões. */
  conclusions?: string;
}

/**
 * O gancho do resultado: quando `ready` passa de falso para verdadeiro (o dado acabou de existir), os cartões entram em
 * sequência curta e os vereditos assentam logo depois. Se já estava pronto na montagem (o painel reaberto), não anima: o que
 * não é novidade não ganha movimento. Nunca antes de o dado existir: com `ready` falso nada se move.
 *
 * Fica aqui pronto para o painel de resultado e os Juízes; a ligação se faz no componente que os mostra, com os seletores
 * dos cartões e dos selos (veja `docs/redesign/movimento.md`).
 */
export function useResultReveal(
  scope: RefObject<HTMLElement | null>,
  ready: boolean,
  targets: ResultRevealTargets,
  deps: DependencyList = []
): void {
  const wasReady = useRef(ready);
  useMotion(scope, () => {
    if (!ready || wasReady.current) return;
    const root = scope.current;
    if (!root) return;
    const cards = targets.cards ? Array.from(root.querySelectorAll(targets.cards)) : [];
    const conclusions = targets.conclusions ? Array.from(root.querySelectorAll(targets.conclusions)) : [];
    const tween = revealCards(cards);
    // Os vereditos assentam quando os cartões terminam de entrar, sem passar do teto de uma transição.
    if (conclusions.length > 0)
      concludeIn(conclusions, { delay: tween ? tween.totalDuration() * 0.5 : 0, stagger: 0.06 });
  }, [ready, ...deps]);
  useEffect(() => {
    wasReady.current = ready;
  }, [ready]);
}
