import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import type { BrainRendererOptions } from '../../../../components/brain/render/brain-renderer';
import { createCanvasRenderer } from '../../../../components/brain/render/canvas-renderer';
import { FALLBACK } from '../../../../components/brain/render/brain-palette';

/** Um contexto que aceita qualquer chamada: o jsdom não desenha, e aqui só interessa o que o canvas expõe e como reage. */
const fakeContext = new Proxy(
  {},
  {
    get: (_target, name: string) =>
      name === 'createRadialGradient' ? () => ({ addColorStop: () => undefined }) : () => undefined,
    set: () => true
  }
) as unknown as CanvasRenderingContext2D;

class QuietResizeObserver {
  observe() {}
  disconnect() {}
}

function options(overrides: Partial<BrainRendererOptions> = {}): BrainRendererOptions {
  const container = document.createElement('div');
  document.body.appendChild(container);
  return {
    container,
    appearance: { reducedMotion: false, highContrast: false },
    palette: () => FALLBACK,
    onSelect: vi.fn(),
    ...overrides
  };
}

describe('o canvas do mapa é só apresentação', () => {
  beforeEach(() => {
    vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockImplementation(() => fakeContext as never);
    vi.stubGlobal('ResizeObserver', QuietResizeObserver);
    vi.spyOn(window, 'requestAnimationFrame').mockImplementation(() => 1);
  });

  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
    document.body.innerHTML = '';
  });

  it('não é focável: sem tabindex, escondido da árvore de acessibilidade, então não há foco invisível nem controle sem nome', () => {
    const { container, ...rest } = options();
    createCanvasRenderer({ container, ...rest });
    const canvas = container.querySelector('canvas')!;

    expect(canvas.hasAttribute('tabindex')).toBe(false);
    expect(canvas).toHaveAttribute('aria-hidden', 'true');
    // Nada que o teclado alcance dentro do desenho.
    expect(container.querySelectorAll('[tabindex], a[href], button, input')).toHaveLength(0);
  });

  it('não trata teclas: setas, Esc, mais e menos passam sem mexer na câmera nem ser engolidas', () => {
    const { container, ...rest } = options();
    createCanvasRenderer({ container, ...rest });
    const canvas = container.querySelector('canvas')!;

    for (const key of ['ArrowRight', 'ArrowUp', 'w', 'Escape', '+', '-']) {
      const event = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true });
      canvas.dispatchEvent(event);
      expect(event.defaultPrevented).toBe(false);
    }
  });

  it('girar, deslocar e trocar a aparência pedem, cada um, um quadro novo', () => {
    const pending: FrameRequestCallback[] = [];
    vi.spyOn(window, 'requestAnimationFrame').mockImplementation((callback) => pending.push(callback));
    const { container, ...rest } = options();
    const renderer = createCanvasRenderer({ container, ...rest });
    const flush = () => pending.splice(0).forEach((callback) => callback(16));
    flush();
    expect(pending).toHaveLength(0);

    renderer.turn(1, 0);
    expect(pending).toHaveLength(1);
    flush();

    renderer.pan(0, 1);
    expect(pending).toHaveLength(1);
    flush();

    renderer.setAppearance({ reducedMotion: true, highContrast: true });
    expect(pending).toHaveLength(1);
  });

  it('trocar a aparência relê a paleta, e depois de descartar nada mais responde', () => {
    const palette = vi.fn(() => FALLBACK);
    const { container, ...rest } = options({ palette });
    const renderer = createCanvasRenderer({ container, ...rest });
    const before = palette.mock.calls.length;

    renderer.setAppearance({ reducedMotion: false, highContrast: true });
    expect(palette.mock.calls.length).toBe(before + 1);

    renderer.dispose();
    renderer.setAppearance({ reducedMotion: true, highContrast: false });
    renderer.turn(1, 1);
    renderer.pan(1, 1);
    expect(palette.mock.calls.length).toBe(before + 1);
    expect(container.querySelector('canvas')).toBeNull();
  });
});
