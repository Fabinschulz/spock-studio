import { afterEach, describe, expect, it, vi } from 'vitest';

import { mockMotionPreference, resetMotionAfterEach } from '@/test/motion';

import {
  arriveIn,
  changeIn,
  concludeIn,
  createFrameGate,
  gsap,
  markIn,
  MAX_TRANSITION,
  motionAllowed,
  noticeIn,
  revealCards,
  staggerFor,
  tickWhileVisible
} from './motion';

resetMotionAfterEach();

function boxes(count: number): HTMLElement[] {
  return Array.from({ length: count }, () => document.body.appendChild(document.createElement('div')));
}

afterEach(() => {
  document.body.replaceChildren();
});

describe('motionAllowed', () => {
  it('sem matchMedia (testes, ambientes antigos) nada se move', () => {
    expect(motionAllowed()).toBe(false);
  });

  it('segue a preferência da pessoa', () => {
    const preference = mockMotionPreference(true);
    expect(motionAllowed()).toBe(true);
    preference.set(false);
    expect(motionAllowed()).toBe(false);
  });
});

describe('staggerFor', () => {
  it('um alvo só não precisa de intervalo', () => {
    expect(staggerFor(1)).toBe(0);
    expect(staggerFor(0)).toBe(0);
  });

  it('a sequência inteira cabe no teto de uma transição, mesmo com muitos alvos', () => {
    for (const count of [2, 5, 12, 40]) {
      const stagger = staggerFor(count, 0.22);
      expect(stagger * (count - 1) + 0.22).toBeLessThanOrEqual(MAX_TRANSITION + 1e-9);
    }
  });

  it('com poucos alvos usa o intervalo preferido', () => {
    expect(staggerFor(2, 0.22, 0.05)).toBe(0.05);
  });
});

describe('createFrameGate', () => {
  it('sem teto, todo quadro passa', () => {
    const gate = createFrameGate(0);
    expect(gate(16)).toBe(16);
    expect(gate(7)).toBe(7);
  });

  it('com teto, devolve o tempo acumulado só quando o intervalo fecha', () => {
    const gate = createFrameGate(20); // 50 ms
    expect(gate(16)).toBeNull();
    expect(gate(16)).toBeNull();
    expect(gate(16)).toBeNull();
    expect(gate(16)).toBe(64);
    expect(gate(16)).toBeNull();
  });

  it('devolve quanto tempo passou, para a cena andar o que deixou de andar', () => {
    const gate = createFrameGate(10); // 100 ms
    expect(gate(60)).toBeNull();
    expect(gate(60)).toBe(120);
    expect(gate(60)).toBeNull();
  });
});

describe('helpers de entrada e mudança', () => {
  const helpers = {
    changeIn,
    arriveIn,
    markIn,
    noticeIn,
    revealCards,
    concludeIn
  };

  it.each(Object.keys(helpers))('%s não cria animação com movimento reduzido: o conteúdo fica final', (name) => {
    mockMotionPreference(false);
    const [target] = boxes(1);
    const tween = helpers[name as keyof typeof helpers](target!);

    expect(tween).toBeNull();
    expect(target!.style.opacity).toBe('');
    expect(target!.style.transform).toBe('');
    expect(gsap.getTweensOf(target!)).toHaveLength(0);
  });

  it.each(Object.keys(helpers))('%s anima só opacidade e transform, e cabe no teto', (name) => {
    mockMotionPreference(true);
    const targets = boxes(8);
    const tween = helpers[name as keyof typeof helpers](targets);

    expect(tween).not.toBeNull();
    expect(tween!.totalDuration()).toBeLessThanOrEqual(MAX_TRANSITION + 1e-9);
    // Nada que force o navegador a recalcular o layout: só opacidade e transform.
    const layout = [
      'width',
      'height',
      'top',
      'left',
      'right',
      'bottom',
      'margin',
      'padding',
      'inlineSize',
      'blockSize'
    ];
    expect(Object.keys(tween!.vars).filter((key) => layout.includes(key))).toEqual([]);
    // Começa do estado inicial já no primeiro quadro: não há um instante com o conteúdo final antes da entrada.
    expect(targets[0]!.style.opacity !== '' || targets[0]!.style.transform !== '').toBe(true);
  });

  it('changeIn nunca esconde o conteúdo por completo, para não piscar', () => {
    mockMotionPreference(true);
    const [target] = boxes(1);
    changeIn(target!);

    expect(Number(target!.style.opacity)).toBeGreaterThan(0.2);
  });

  it('noticeIn é de uma vez só: não repete nem pulsa', () => {
    mockMotionPreference(true);
    const [target] = boxes(1);
    const tween = noticeIn(target!);

    expect(tween!.repeat()).toBe(0);
    expect(tween!.yoyo()).toBe(false);
  });

  it('o que o reverter desfaz volta ao estado original', () => {
    mockMotionPreference(true);
    const [target] = boxes(1);
    const tween = changeIn(target!);
    tween!.revert();

    expect(target!.style.opacity).toBe('');
    expect(target!.style.transform).toBe('');
  });
});

describe('tickWhileVisible', () => {
  function setHidden(hidden: boolean) {
    Object.defineProperty(document, 'hidden', { configurable: true, get: () => hidden });
    document.dispatchEvent(new Event('visibilitychange'));
  }

  afterEach(() => {
    Object.defineProperty(document, 'hidden', { configurable: true, get: () => false });
    vi.restoreAllMocks();
  });

  it('liga o ouvinte com a aba à vista e desliga ao escondê-la', () => {
    const tick = vi.fn();
    const stop = tickWhileVisible(tick);
    gsap.ticker.tick();
    expect(tick).toHaveBeenCalledTimes(1);

    setHidden(true);
    gsap.ticker.tick();
    expect(tick).toHaveBeenCalledTimes(1);

    setHidden(false);
    gsap.ticker.tick();
    expect(tick).toHaveBeenCalledTimes(2);

    stop();
    gsap.ticker.tick();
    expect(tick).toHaveBeenCalledTimes(2);
  });

  it('começa desligado se a aba já está escondida e não deixa ouvinte para trás', () => {
    const tick = vi.fn();
    setHidden(true);
    const stop = tickWhileVisible(tick);
    gsap.ticker.tick();
    expect(tick).not.toHaveBeenCalled();

    stop();
    setHidden(false);
    gsap.ticker.tick();
    expect(tick).not.toHaveBeenCalled();
  });
});
