import { act, cleanup, render } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { mockMotionPreference, resetMotionAfterEach } from '@/test/motion';

import { gsap } from '../motion';
import { NeuralBackdrop } from './neural-backdrop';

resetMotionAfterEach();

let alphas: number[] = [];
let context: Record<string, ReturnType<typeof vi.fn>>;

beforeEach(() => {
  alphas = [];
  context = {
    clearRect: vi.fn(),
    beginPath: vi.fn(),
    moveTo: vi.fn(),
    lineTo: vi.fn(),
    stroke: vi.fn(),
    arc: vi.fn(),
    fill: vi.fn(),
    setTransform: vi.fn()
  };
  Object.defineProperty(context, 'globalAlpha', { set: (value: number) => alphas.push(value), get: () => 1 });
  vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockReturnValue(context as unknown as CanvasRenderingContext2D);
});

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
  Object.defineProperty(document, 'hidden', { configurable: true, get: () => false });
});

function clears(): number {
  return context.clearRect!.mock.calls.length;
}

function frames(count: number) {
  for (let i = 0; i < count; i++) gsap.ticker.tick();
}

function setHidden(hidden: boolean) {
  Object.defineProperty(document, 'hidden', { configurable: true, get: () => hidden });
  document.dispatchEvent(new Event('visibilitychange'));
}

describe('NeuralBackdrop', () => {
  it('é decorativo: some para leitores de tela e não recebe clique', () => {
    mockMotionPreference(true);
    const { container } = render(<NeuralBackdrop />);

    expect(container.querySelector('canvas')).toHaveAttribute('aria-hidden', 'true');
  });

  it('com movimento reduzido e `off`, nem cria o canvas', () => {
    mockMotionPreference(false);
    const { container } = render(<NeuralBackdrop reducedMotion="off" />);

    expect(container.querySelector('canvas')).toBeNull();
    expect(clears()).toBe(0);
  });

  it('com movimento reduzido e `still`, desenha a rede parada, sem relógio', () => {
    mockMotionPreference(false);
    const { container } = render(<NeuralBackdrop reducedMotion="still" />);
    const drawn = clears();

    expect(container.querySelector('canvas')).not.toBeNull();
    expect(drawn).toBeGreaterThan(0);
    frames(5);
    expect(clears()).toBe(drawn);
  });

  it('com movimento liberado, redesenha a cada quadro', () => {
    mockMotionPreference(true);
    render(<NeuralBackdrop />);
    const before = clears();

    frames(4);
    expect(clears()).toBe(before + 4);
  });

  it('limita os quadros por segundo', () => {
    mockMotionPreference(true);
    render(<NeuralBackdrop maxFps={1} />);
    const before = clears();

    frames(10);
    expect(clears()).toBe(before);
  });

  it('pausa com a aba escondida e volta quando ela reaparece', () => {
    mockMotionPreference(true);
    render(<NeuralBackdrop />);
    frames(1);
    const running = clears();

    act(() => setHidden(true));
    frames(5);
    expect(clears()).toBe(running);

    act(() => setHidden(false));
    frames(2);
    expect(clears()).toBe(running + 2);
  });

  it('pausada não anda, e sair do ar não deixa relógio para trás', () => {
    mockMotionPreference(true);
    const { rerender, unmount } = render(<NeuralBackdrop paused />);
    const before = clears();
    frames(3);
    expect(clears()).toBe(before);

    rerender(<NeuralBackdrop />);
    frames(2);
    expect(clears()).toBe(before + 2);

    unmount();
    frames(3);
    expect(clears()).toBe(before + 2);
  });

  it('a preferência por movimento reduzido no meio do uso para a rede', () => {
    const preference = mockMotionPreference(true);
    render(<NeuralBackdrop />);
    frames(1);
    const running = clears();

    act(() => preference.set(false));
    frames(5);
    expect(clears()).toBe(running);
  });

  it('a intensidade baixa deixa tudo mais fraco', () => {
    mockMotionPreference(false);
    render(<NeuralBackdrop intensity={0.4} />);

    expect(Math.max(...alphas.filter((alpha) => alpha !== 1))).toBeLessThanOrEqual(0.4);
  });
});
