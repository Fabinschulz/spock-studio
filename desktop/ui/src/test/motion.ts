import { gsap } from 'gsap';
import { afterEach } from 'vitest';

type Listener = () => void;

export interface MotionPreference {
  /** Troca a preferência e avisa quem escuta, como o sistema faz ao mudar a opção de movimento reduzido. */
  set(allowed: boolean): void;
}

const original = window.matchMedia;

/**
 * Faz o `matchMedia` do jsdom responder à consulta de movimento: `allowed` é a pessoa não ter pedido movimento reduzido. O que
 * não for essa consulta não casa. Sem chamar isto, o jsdom não tem `matchMedia` e nada anima, que é o padrão dos testes.
 */
export function mockMotionPreference(allowed: boolean): MotionPreference {
  let current = allowed;
  const listeners = new Set<Listener>();
  window.matchMedia = ((query: string) => ({
    get matches() {
      return query.includes('no-preference') ? current : false;
    },
    media: query,
    addEventListener: (_type: string, listener: Listener) => listeners.add(listener),
    removeEventListener: (_type: string, listener: Listener) => listeners.delete(listener),
    addListener: (listener: Listener) => listeners.add(listener),
    removeListener: (listener: Listener) => listeners.delete(listener)
  })) as unknown as typeof window.matchMedia;
  return {
    set(next) {
      current = next;
      for (const listener of [...listeners]) listener();
    }
  };
}

export function restoreMotionPreference(): void {
  window.matchMedia = original;
  gsap.globalTimeline.clear();
}

/** Registra a limpeza: cada teste começa sem `matchMedia` e sem tween perdido do teste anterior. */
export function resetMotionAfterEach(): void {
  afterEach(() => {
    restoreMotionPreference();
  });
}
