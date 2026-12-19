import { CAMERA, createCamera, flyTo, orbit, project, stepFlight, walk, zoomAt } from './brain-camera';
import type { BrainRenderer, BrainRendererOptions, CreateBrainRenderer } from './brain-renderer';
import { drawEdges } from './canvas-draw-edges';
import { drawLabels } from './canvas-draw-labels';
import { drawNodes } from './canvas-draw-nodes';
import { depthOrder, type DrawFrame } from './canvas-frame';
import { pickNode } from './canvas-hit-test';
import { attachCanvasInput } from './canvas-input';
import { createNodeScales } from './canvas-node-scale';
import { buildCanvasScene, pointOf, type CanvasScene } from './canvas-scene';
import { easeOut, VIEW } from './canvas-view';

/**
 * O desenho do mapa em canvas 2D, com câmera própria: gira ao arrastar, aproxima em direção ao cursor, voa até o nó no duplo
 * clique e anda pelas setas. Só desenha quando algo muda (sem laço contínuo, sem giro sozinho). Cores dos tokens do produto.
 */
export const createCanvasRenderer: CreateBrainRenderer = (options: BrainRendererOptions): BrainRenderer => {
  const { container, reducedMotion, palette, onSelect, onActivate } = options;

  const canvas = document.createElement('canvas');
  const context = canvas.getContext('2d');
  if (!context) throw new Error('Canvas 2D indisponível.');
  const ctx = context;
  canvas.tabIndex = 0;
  canvas.setAttribute('aria-hidden', 'true');
  Object.assign(canvas.style, {
    display: 'block',
    width: '100%',
    height: '100%',
    cursor: 'grab',
    touchAction: 'none',
    outline: 'none'
  });
  container.appendChild(canvas);

  const camera = createCamera();
  const scales = createNodeScales(reducedMotion);
  let colors = palette();
  let scene: CanvasScene | null = null;
  let width = 0;
  let height = 0;
  let frame = 0;
  let disposed = false;
  let dirty = true;
  let entryStartedAt: number | null = null;
  let entered = false;
  let autoRotate = false;
  let showLabels = true;
  let lastTick = 0;

  function schedule() {
    if (disposed || frame !== 0) return;
    frame = requestAnimationFrame(tick);
  }

  function invalidate() {
    dirty = true;
    schedule();
  }

  function resize() {
    const ratio = Math.min(2, window.devicePixelRatio || 1);
    width = canvas.clientWidth;
    height = canvas.clientHeight;
    if (width === 0 || height === 0) return;
    canvas.width = Math.round(width * ratio);
    canvas.height = Math.round(height * ratio);
    ctx.setTransform(ratio, 0, 0, ratio, 0, 0);
    invalidate();
  }
  const observer = new ResizeObserver(resize);
  observer.observe(canvas);
  resize();

  const progress = () =>
    entryStartedAt === null ? 1 : easeOut(Math.min(1, (performance.now() - entryStartedAt) / VIEW.entryMs));

  const stage = () => ({ width, height });

  function flyToNode(id: string) {
    if (!scene || disposed) return;
    const index = scene.ids.indexOf(id);
    if (index === -1) return;
    flyTo(camera, pointOf(scene, index, 1), VIEW.focusDistance);
    invalidate();
  }

  const home = () => {
    orbit(camera, CAMERA.home.rot, CAMERA.home.tilt);
    flyTo(camera, CAMERA.home.target, CAMERA.home.distance);
    invalidate();
  };

  const centerZoom = (factor: number) => {
    zoomAt(camera, width / 2, height / 2, factor, width, height);
    invalidate();
  };

  const input = attachCanvasInput({
    canvas,
    camera,
    stage,
    pick: (x, y) => (scene ? pickNode(scene, camera, progress(), stage(), x, y) : null),
    invalidate,
    onSelect,
    onActivate,
    flyToNode,
    home,
    zoomAtCenter: centerZoom
  });

  /** Desenha um quadro; devolve se ainda há animação de escala para terminar. */
  function draw(): boolean {
    ctx.clearRect(0, 0, width, height);
    const target = scene;
    if (!target || width === 0) return false;
    const k = progress();
    const drawing: DrawFrame = {
      ctx,
      scene: target,
      colors,
      stage: stage(),
      projected: target.base.map((_, index) => project(camera, pointOf(target, index, k), width, height)),
      k,
      selectedId: target.model.selectedId,
      hoveredId: input.hovered()
    };
    drawEdges(drawing);
    const order = depthOrder(target, drawing.projected);
    const animating = drawNodes(drawing, order, scales);
    drawLabels(drawing, order, scales, {
      fontFamily: getComputedStyle(canvas).fontFamily || 'sans-serif',
      showAll: showLabels
    });
    return animating;
  }

  function tick(now: number) {
    frame = 0;
    if (disposed) return;
    if (document.hidden) {
      dirty = true;
      return;
    }
    let moving = false;
    const keys = input.walking;
    if (keys.size) {
      const has = (...names: string[]) => names.some((name) => keys.has(name));
      walk(
        camera,
        (has('d', 'arrowright') ? 1 : 0) - (has('a', 'arrowleft') ? 1 : 0),
        (has('w', 'arrowup') ? 1 : 0) - (has('s', 'arrowdown') ? 1 : 0)
      );
      moving = true;
    }
    if (camera.fly) {
      stepFlight(camera, { instant: reducedMotion });
      moving = true;
    }
    // Gira sozinho enquanto ninguém mexe: o cursor sobre um item, o arrasto, o voo e as setas seguram o giro.
    const elapsed = lastTick === 0 ? 0 : Math.min(0.1, (now - lastTick) / 1000);
    lastTick = now;
    if (autoRotate && !input.dragging() && input.hovered() === null && !camera.fly && !moving && scene !== null) {
      orbit(camera, camera.rot + VIEW.spin * elapsed, camera.tilt);
      moving = true;
    }
    const entering = entryStartedAt !== null;
    if (entering && now - (entryStartedAt ?? 0) >= VIEW.entryMs) entryStartedAt = null;
    if (!dirty && !moving && !entering) return;
    dirty = false;
    const settling = draw();
    if (moving || entryStartedAt !== null || settling) schedule();
  }

  return {
    setScene(model) {
      if (disposed) return;
      colors = palette();
      scene = buildCanvasScene(model);
      if (!entered && !reducedMotion && model.positions.size > 0) {
        entryStartedAt = performance.now();
      } else {
        entryStartedAt = null;
      }
      entered = true;
      invalidate();
    },
    setAutoRotate(on) {
      autoRotate = on && !disposed;
      lastTick = 0;
      invalidate();
    },
    setLabels(on) {
      showLabels = on;
      invalidate();
    },
    focus: flyToNode,
    resetCamera: home,
    zoom: centerZoom,
    dispose() {
      if (disposed) return;
      disposed = true;
      cancelAnimationFrame(frame);
      observer.disconnect();
      input.dispose();
      scene = null;
      scales.clear();
      canvas.remove();
    }
  };
};
