import { nodeSize } from '../../../domain/brain/brain-layout';
import type { BrainEdge, BrainNode } from '../../../domain/brain/brain-model';
import { lineStyle, NODE_SHAPE, nodeTone, type NodeShape } from '../../../domain/brain/brain-scene';
import {
  CAMERA,
  createCamera,
  flyTo,
  orbit,
  project,
  stepFlight,
  walk,
  worldScale,
  zoomAt,
  type Projected,
  type Vec3
} from './brain-camera';
import type { BrainRenderer, BrainRendererOptions, BrainSceneModel, CreateBrainRenderer } from './brain-renderer';

/** Os números do desenho, nomeados para a validação medir e corrigir num lugar só. */
const VIEW = {
  entryMs: 600,
  clickTolerancePx: 4,
  /** Quanto do que os filtros escondem ainda aparece, como sombra. */
  dimmed: 0.14,
  faded: 0.3,
  /** Daqui para cima de aproximação os arquivos ganham rótulo. */
  labelZoom: 2.6,
  maxLabels: 40,
  /** Distância do voo até um nó. */
  focusDistance: 0.35,
  /** Giro automático, em radianos por segundo: devagar o bastante para ler e para clicar. */
  spin: 0.11,
  /** Curvatura das ligações, em fração do comprimento. */
  curve: 0.12,
  hoverScale: 1.2,
  selectScale: 1.35,
  /** Opacidade de quem está a dois saltos e de quem está mais longe do item escolhido. */
  focusSecond: 0.6,
  focusFar: 0.3
} as const;

type Rgb = readonly [number, number, number];
type EdgeGroup = 'structure' | 'detected' | 'declared' | 'broken' | 'linked';
type Box = readonly [number, number, number, number];

const GROUP_STYLE: Record<EdgeGroup, { alpha: number; width: number; dash: readonly number[] }> = {
  structure: { alpha: 0.26, width: 0.8, dash: [] },
  detected: { alpha: 0.55, width: 0.9, dash: [] },
  declared: { alpha: 0.8, width: 1, dash: [6, 4] },
  broken: { alpha: 0.6, width: 1, dash: [1.5, 4] },
  linked: { alpha: 0.95, width: 1.5, dash: [] }
};

const WALK_KEYS = new Set(['w', 'a', 's', 'd', 'arrowup', 'arrowdown', 'arrowleft', 'arrowright']);

const TAU = Math.PI * 2;
const lighten = ([r, g, b]: Rgb, amount: number): Rgb => [
  r + (255 - r) * amount,
  g + (255 - g) * amount,
  b + (255 - b) * amount
];
const clamp = (value: number, min = 0, max = 1) => Math.max(min, Math.min(max, value));
const rgb = (hex: number): Rgb => [(hex >> 16) & 255, (hex >> 8) & 255, hex & 255];
const rgba = ([r, g, b]: Rgb, alpha: number) => `rgba(${r},${g},${b},${clamp(alpha)})`;
const easeOut = (t: number) => 1 - Math.pow(1 - t, 3);
const clip = (text: string, max: number) => (text.length > max ? `${text.slice(0, max - 1)}…` : text);

const groupOf = (edge: BrainEdge, linked: boolean): EdgeGroup => (linked ? 'linked' : lineStyle(edge));

interface Built {
  model: BrainSceneModel;
  nodes: BrainNode[];
  ids: string[];
  /** Posição de cada nó no mundo, sem a animação de entrada. */
  base: Vec3[];
  /** Raio de cada nó, em unidades do mundo. */
  radii: number[];
  /** Por grupo de linha: pares de índices de nó. */
  edges: Map<EdgeGroup, [number, number][]>;
}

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
  let colors = palette();
  let built: Built | null = null;
  let width = 0;
  let height = 0;
  let frame = 0;
  let disposed = false;
  let dirty = true;
  let hovered: string | null = null;
  let entryStartedAt: number | null = null;
  let entered = false;
  let autoRotate = false;
  let showLabels = true;
  let lastTick = 0;
  let drag: { x: number; y: number; rot: number; tilt: number; moved: boolean } | null = null;
  const keys = new Set<string>();
  const scales = new Map<string, number>();

  const text = () => rgb(colors.text);
  const neutral = () => rgb(colors.neutral);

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

  function pointOf(target: Built, index: number, k: number): Vec3 {
    const at = target.base[index] ?? [0, 0, 0];
    return [at[0] * k, at[1] * k, at[2] * k];
  }

  function tone(node: BrainNode, selected: boolean): Rgb {
    switch (nodeTone(node, selected)) {
      case 'selected':
        return rgb(colors.accent);
      case 'danger':
        return rgb(colors.danger);
      case 'warning':
        return rgb(colors.warning);
      case 'info':
        return rgb(colors.info);
      default: {
        // Sem alerta não é sem hierarquia: o projeto é o mais claro, o módulo um tom abaixo, o arquivo o mais discreto.
        if (node.category === 'project') return text();
        const [t, n] = [text(), neutral()];
        return node.category === 'module' ? [(t[0] + n[0]) / 2, (t[1] + n[1]) / 2, (t[2] + n[2]) / 2] : n;
      }
    }
  }

  function build(model: BrainSceneModel): Built {
    const nodes = model.graph.nodes.filter((node) => model.positions.has(node.id));
    const indexOf = new Map(nodes.map((node, index) => [node.id, index]));
    const scale = worldScale(model.positions);
    const relations = new Map<string, number>();
    for (const edge of model.graph.edges) {
      if (edge.kind === 'contains') continue;
      relations.set(edge.source, (relations.get(edge.source) ?? 0) + 1);
      relations.set(edge.target, (relations.get(edge.target) ?? 0) + 1);
    }
    const base = nodes.map((node): Vec3 => {
      const at = model.positions.get(node.id) ?? [0, 0, 0];
      return [at[0] * scale, at[1] * scale, at[2] * scale];
    });
    const radii = nodes.map((node) => nodeSize(node, relations.get(node.id) ?? 0) * scale);

    const edges = new Map<EdgeGroup, [number, number][]>();
    for (const edge of model.graph.edges) {
      const from = indexOf.get(edge.source);
      const to = indexOf.get(edge.target);
      // Filtrar esconde: uma aresta só aparece quando os dois lados passam.
      if (from === undefined || to === undefined || !model.visible.has(edge.source) || !model.visible.has(edge.target))
        continue;
      const linked =
        model.selectedId !== null && (edge.source === model.selectedId || edge.target === model.selectedId);
      // Uma ligação com ponta esmaecida só aparece quando toca o item escolhido: o resto polui o que o período destacou.
      if (!linked && (model.faded?.has(edge.source) || model.faded?.has(edge.target))) continue;
      const group = groupOf(edge, linked);
      const list = edges.get(group) ?? [];
      list.push([from, to]);
      edges.set(group, list);
    }
    return { model, nodes, ids: nodes.map((node) => node.id), base, radii, edges };
  }

  const pixelRadius = (target: Built, index: number, p: Projected) =>
    clamp((target.radii[index] ?? 0) * Math.min(width, height) * CAMERA.fill * p.f, 2, 28);

  // Mais fundo na vista, mais apagado: dá a profundidade sem névoa.
  const depthFade = (p: Projected) => clamp(0.95 - p.z * 0.9, 0.35, 1);

  /** Com algo escolhido, o vizinho direto fica pleno e o resto recua em degraus: o olho vai para a relação. */
  function focusOf(model: BrainSceneModel, id: string): number {
    if (!model.depths) return 1;
    const hops = model.depths.get(id) ?? 99;
    return hops <= 1 ? 1 : hops === 2 ? VIEW.focusSecond : VIEW.focusFar;
  }

  /** A escala do nó sobe ao passar o cursor e ao escolher, sem salto; com movimento reduzido vai direto. */
  function scaleOf(id: string, chosen: boolean): { value: number; moving: boolean } {
    const goal = chosen ? VIEW.selectScale : id === hovered ? VIEW.hoverScale : 1;
    const current = scales.get(id) ?? 1;
    const next = reducedMotion || Math.abs(goal - current) < 0.004 ? goal : current + (goal - current) * 0.28;
    if (next === 1) scales.delete(id);
    else scales.set(id, next);
    return { value: next, moving: next !== goal };
  }

  function overlaps(box: Box, taken: Box[]) {
    return taken.some((other) => box[0] < other[2] && box[2] > other[0] && box[1] < other[3] && box[3] > other[1]);
  }

  /** O contorno do nó pela forma da categoria; o círculo é o padrão e o mais barato. */
  function shapePath(shape: NodeShape, x: number, y: number, radius: number) {
    ctx.beginPath();
    if (shape === 'circle' || radius < 4) {
      ctx.arc(x, y, radius, 0, TAU);
    } else if (shape === 'square') {
      ctx.roundRect(x - radius * 0.88, y - radius * 0.88, radius * 1.76, radius * 1.76, radius * 0.28);
    } else {
      const sides = shape === 'diamond' ? 4 : shape === 'triangle' ? 3 : 6;
      const reach = shape === 'diamond' ? radius * 1.2 : shape === 'triangle' ? radius * 1.25 : radius * 1.05;
      for (let i = 0; i < sides; i += 1) {
        const angle = (i / sides) * TAU - Math.PI / 2;
        const px = x + Math.cos(angle) * reach;
        const py = y + Math.sin(angle) * reach;
        if (i === 0) ctx.moveTo(px, py);
        else ctx.lineTo(px, py);
      }
      ctx.closePath();
    }
  }

  /** Um nó com volume (luz no alto à esquerda) e aro fino; o halo só aparece em quem está em foco. */
  function drawNode(x: number, y: number, radius: number, color: Rgb, alpha: number, halo: number, shape: NodeShape) {
    if (halo > 0) {
      const glow = ctx.createRadialGradient(x, y, radius * 0.6, x, y, radius * 3.4);
      glow.addColorStop(0, rgba(color, 0.28 * alpha * halo));
      glow.addColorStop(1, rgba(color, 0));
      ctx.beginPath();
      ctx.arc(x, y, radius * 3.4, 0, TAU);
      ctx.fillStyle = glow;
      ctx.fill();
    }
    shapePath(shape, x, y, radius);
    if (radius >= 4) {
      const body = ctx.createRadialGradient(x - radius * 0.35, y - radius * 0.4, radius * 0.1, x, y, radius);
      body.addColorStop(0, rgba(lighten(color, 0.4), alpha));
      body.addColorStop(1, rgba(color, alpha));
      ctx.fillStyle = body;
    } else {
      ctx.fillStyle = rgba(color, alpha);
    }
    ctx.fill();
    ctx.lineWidth = 1;
    ctx.strokeStyle = rgba(lighten(color, 0.55), 0.32 * alpha);
    ctx.stroke();
  }

  /** Uma pílula de rótulo, arredondada, com um ponto da cor do nó; devolve falso quando cobriria outra. */
  function pill(label: string, x: number, y: number, color: Rgb, taken: Box[], lit: boolean) {
    const w = ctx.measureText(label).width + 34;
    const h = 24;
    const left = x - w / 2;
    const top = y - h / 2;
    const box: Box = [left - 3, top - 3, left + w + 3, top + h + 3];
    if (overlaps(box, taken)) return false;
    taken.push(box);
    ctx.save();
    if (lit) {
      ctx.shadowColor = 'rgba(0,0,0,0.4)';
      ctx.shadowBlur = 14;
      ctx.shadowOffsetY = 4;
    }
    ctx.beginPath();
    ctx.roundRect(left, top, w, h, h / 2);
    ctx.fillStyle = rgba(rgb(colors.background), 0.88);
    ctx.fill();
    ctx.restore();
    ctx.lineWidth = 1;
    ctx.strokeStyle = rgba(lit ? color : text(), lit ? 0.7 : 0.14);
    ctx.stroke();
    ctx.beginPath();
    ctx.arc(left + 13, top + h / 2, 3.5, 0, TAU);
    ctx.fillStyle = rgba(color, 1);
    ctx.fill();
    ctx.fillStyle = rgba(text(), 0.95);
    ctx.textAlign = 'left';
    ctx.textBaseline = 'middle';
    ctx.fillText(label, left + 23, top + h / 2 + 0.5);
    return true;
  }

  /** Desenha um quadro; devolve se ainda há animação de escala para terminar. */
  function draw(): boolean {
    ctx.clearRect(0, 0, width, height);
    if (!built || width === 0) return false;
    const target = built;
    const { model } = target;
    const k = progress();
    const projected = target.base.map((_, index) => project(camera, pointOf(target, index, k), width, height));
    const selected = model.selectedId;
    let animating = false;

    for (const [group, pairs] of target.edges) {
      const style = GROUP_STYLE[group];
      // Com algo escolhido, o resto da rede recua para a relação dele aparecer.
      const recede = selected !== null && group !== 'linked' ? 0.55 : 1;
      const color = group === 'linked' ? rgb(colors.accent) : neutral();
      ctx.beginPath();
      for (const [from, to] of pairs) {
        const a = projected[from];
        const b = projected[to];
        if (!a || !b || a.off || b.off) continue;
        // Curva suave, sempre para o mesmo lado de um par: a rede respira em vez de virar grade de linhas retas.
        const bend = ((from * 31 + to * 17) & 1 ? 1 : -1) * VIEW.curve;
        ctx.moveTo(a.x, a.y);
        ctx.quadraticCurveTo((a.x + b.x) / 2 - (b.y - a.y) * bend, (a.y + b.y) / 2 + (b.x - a.x) * bend, b.x, b.y);
      }
      ctx.setLineDash([...style.dash]);
      ctx.lineCap = 'round';
      if (group === 'linked') {
        ctx.strokeStyle = rgba(color, 0.2);
        ctx.lineWidth = style.width + 3;
        ctx.stroke();
      }
      ctx.strokeStyle = rgba(color, style.alpha * recede);
      ctx.lineWidth = style.width;
      ctx.stroke();
    }
    ctx.setLineDash([]);

    const order = target.nodes
      .map((node, index) => ({ node, index, p: projected[index] as Projected }))
      .filter((item) => !item.p.off)
      .sort((a, b) => b.p.zc - a.p.zc);

    for (const { node, index, p } of order) {
      const chosen = node.id === selected;
      const scale = scaleOf(node.id, chosen);
      animating ||= scale.moving;
      const radius = pixelRadius(target, index, p) * scale.value * (0.25 + 0.75 * k);
      const alpha =
        depthFade(p) *
        focusOf(model, node.id) *
        (model.visible.has(node.id) ? (model.faded?.has(node.id) ? VIEW.faded : 1) : VIEW.dimmed);
      drawNode(
        p.x,
        p.y,
        radius,
        tone(node, chosen),
        alpha,
        chosen ? 1 : node.id === hovered ? 0.6 : 0,
        NODE_SHAPE[node.category]
      );
      if (chosen || node.id === hovered) {
        ctx.beginPath();
        ctx.arc(p.x, p.y, radius + 4, 0, TAU);
        ctx.strokeStyle = rgba(text(), chosen ? 0.8 : 0.45);
        ctx.lineWidth = 1.25;
        ctx.stroke();
      }
    }

    ctx.font = `500 12px ${getComputedStyle(canvas).fontFamily || 'sans-serif'}`;
    const taken: Box[] = [];
    let labels = 0;
    const label = (item: (typeof order)[number], lit: boolean) => {
      const { node, index, p } = item;
      const y = p.y - pixelRadius(target, index, p) * (scales.get(node.id) ?? 1) - 18;
      if (pill(clip(node.label, 40), p.x, y, tone(node, node.id === selected), taken, lit)) labels += 1;
    };
    // O que está em foco primeiro, para o rótulo dele nunca perder lugar para outro.
    for (const id of [hovered, selected]) {
      const item = order.find((candidate) => candidate.node.id === id);
      if (item) label(item, true);
    }
    // Depois, do mais perto para o mais longe: o projeto e os módulos sempre, os arquivos só de perto.
    for (let i = order.length - 1; showLabels && i >= 0 && labels < VIEW.maxLabels; i -= 1) {
      const item = order[i];
      if (
        !item ||
        item.node.id === hovered ||
        item.node.id === selected ||
        !model.visible.has(item.node.id) ||
        model.faded?.has(item.node.id)
      )
        continue;
      const near =
        item.node.category === 'file'
          ? item.p.f >= VIEW.labelZoom
          : item.node.category === 'module' || item.node.category === 'project';
      if (near) label(item, false);
    }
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
    if (autoRotate && !drag && hovered === null && !camera.fly && !moving && built !== null) {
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

  const local = (event: { clientX: number; clientY: number }) => {
    const box = canvas.getBoundingClientRect();
    return [event.clientX - box.left, event.clientY - box.top] as const;
  };

  function pick(x: number, y: number): string | null {
    if (!built) return null;
    const target = built;
    let best: string | null = null;
    let bestDistance = Infinity;
    const k = progress();
    target.nodes.forEach((node, index) => {
      if (!target.model.visible.has(node.id)) return;
      const p = project(camera, pointOf(target, index, k), width, height);
      if (p.off) return;
      const reach = Math.max(9, pixelRadius(target, index, p) + 4);
      const d = (p.x - x) ** 2 + (p.y - y) ** 2;
      if (d < reach * reach && d < bestDistance) {
        bestDistance = d;
        best = node.id;
      }
    });
    return best;
  }

  const onWheel = (event: WheelEvent) => {
    event.preventDefault();
    const [x, y] = local(event);
    zoomAt(camera, x, y, Math.exp(event.deltaY * (event.ctrlKey ? 0.01 : 0.0018)), width, height);
    invalidate();
  };
  const onPointerDown = (event: PointerEvent) => {
    canvas.focus();
    drag = { x: event.clientX, y: event.clientY, rot: camera.rot, tilt: camera.tilt, moved: false };
    canvas.setPointerCapture(event.pointerId);
  };
  const onPointerMove = (event: PointerEvent) => {
    if (drag) {
      const dx = event.clientX - drag.x;
      const dy = event.clientY - drag.y;
      if (Math.hypot(dx, dy) > VIEW.clickTolerancePx) drag.moved = true;
      if (drag.moved) {
        orbit(camera, drag.rot + dx * 0.008, drag.tilt + dy * 0.006);
        camera.fly = null;
        invalidate();
      }
      return;
    }
    const [x, y] = local(event);
    const hit = pick(x, y);
    if (hit !== hovered) {
      hovered = hit;
      canvas.style.cursor = hit ? 'pointer' : 'grab';
      invalidate();
    }
  };
  const onPointerUp = (event: PointerEvent) => {
    if (drag && !drag.moved) {
      const [x, y] = local(event);
      const hit = pick(x, y);
      if (hit !== null) onSelect(hit);
    }
    drag = null;
  };
  const onPointerLeave = () => {
    if (drag || hovered === null) return;
    hovered = null;
    invalidate();
  };
  const onDoubleClick = (event: MouseEvent) => {
    if (!built) return;
    const [x, y] = local(event);
    const hit = pick(x, y);
    if (hit === null) return;
    const index = built.ids.indexOf(hit);
    onSelect(hit);
    flyTo(camera, pointOf(built, index, 1), VIEW.focusDistance);
    invalidate();
    onActivate?.(hit);
  };
  const home = () => {
    orbit(camera, CAMERA.home.rot, CAMERA.home.tilt);
    flyTo(camera, CAMERA.home.target, CAMERA.home.distance);
    invalidate();
  };
  const centerZoom = (factor: number) => {
    zoomAt(camera, width / 2, height / 2, factor, width, height);
    invalidate();
  };
  const onKeyDown = (event: KeyboardEvent) => {
    const key = event.key.toLowerCase();
    if (WALK_KEYS.has(key)) {
      keys.add(key);
      event.preventDefault();
      invalidate();
    } else if (key === 'escape') {
      home();
      event.preventDefault();
    } else if (key === '+' || key === '=') {
      centerZoom(0.8);
      event.preventDefault();
    } else if (key === '-') {
      centerZoom(1.25);
      event.preventDefault();
    }
  };
  const onKeyUp = (event: KeyboardEvent) => {
    keys.delete(event.key.toLowerCase());
  };
  const onBlur = () => keys.clear();
  const onVisibility = () => invalidate();

  canvas.addEventListener('wheel', onWheel, { passive: false });
  canvas.addEventListener('pointerdown', onPointerDown);
  canvas.addEventListener('pointermove', onPointerMove);
  canvas.addEventListener('pointerup', onPointerUp);
  canvas.addEventListener('pointerleave', onPointerLeave);
  canvas.addEventListener('dblclick', onDoubleClick);
  canvas.addEventListener('keydown', onKeyDown);
  canvas.addEventListener('keyup', onKeyUp);
  canvas.addEventListener('blur', onBlur);
  document.addEventListener('visibilitychange', onVisibility);

  return {
    setScene(model) {
      if (disposed) return;
      colors = palette();
      built = build(model);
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
    focus(id) {
      if (!built || disposed) return;
      const index = built.ids.indexOf(id);
      if (index === -1) return;
      flyTo(camera, pointOf(built, index, 1), VIEW.focusDistance);
      invalidate();
    },
    resetCamera: home,
    zoom: centerZoom,
    dispose() {
      if (disposed) return;
      disposed = true;
      cancelAnimationFrame(frame);
      observer.disconnect();
      canvas.removeEventListener('wheel', onWheel);
      canvas.removeEventListener('pointerdown', onPointerDown);
      canvas.removeEventListener('pointermove', onPointerMove);
      canvas.removeEventListener('pointerup', onPointerUp);
      canvas.removeEventListener('pointerleave', onPointerLeave);
      canvas.removeEventListener('dblclick', onDoubleClick);
      canvas.removeEventListener('keydown', onKeyDown);
      canvas.removeEventListener('keyup', onKeyUp);
      canvas.removeEventListener('blur', onBlur);
      document.removeEventListener('visibilitychange', onVisibility);
      built = null;
      scales.clear();
      canvas.remove();
    }
  };
};
