import { orbit, zoomAt, type BrainCamera } from './brain-camera';
import { VIEW } from './canvas-view';

const WALK_KEYS = new Set(['w', 'a', 's', 'd', 'arrowup', 'arrowdown', 'arrowleft', 'arrowright']);

interface InputActions {
  canvas: HTMLCanvasElement;
  camera: BrainCamera;
  /** O tamanho atual do palco; muda com o redimensionamento. */
  stage: () => { width: number; height: number };
  /** O nó sob o ponto da tela, ou nulo. */
  pick: (x: number, y: number) => string | null;
  /** Pede um quadro novo. */
  invalidate: () => void;
  onSelect: (id: string | null) => void;
  onActivate?: (id: string) => void;
  /** Voa a câmera até o nó. */
  flyToNode: (id: string) => void;
  home: () => void;
  zoomAtCenter: (factor: number) => void;
}

export interface CanvasInput {
  /** As teclas de caminhada seguradas agora, em minúsculas. */
  walking: ReadonlySet<string>;
  dragging: () => boolean;
  /** O nó sob o cursor, ou nulo. */
  hovered: () => string | null;
  dispose: () => void;
}

interface Drag {
  x: number;
  y: number;
  rot: number;
  tilt: number;
  moved: boolean;
}

/** Os ouvintes do canvas: arrastar gira, a roda aproxima, o clique escolhe, o duplo clique voa e as teclas andam e aproximam. */
export function attachCanvasInput(actions: InputActions): CanvasInput {
  const { canvas, camera, pick, invalidate, onSelect, onActivate } = actions;
  let hovered: string | null = null;
  let drag: Drag | null = null;
  const keys = new Set<string>();

  const local = (event: { clientX: number; clientY: number }) => {
    const box = canvas.getBoundingClientRect();
    return [event.clientX - box.left, event.clientY - box.top] as const;
  };

  const onWheel = (event: WheelEvent) => {
    event.preventDefault();
    const [x, y] = local(event);
    const { width, height } = actions.stage();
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
    const [x, y] = local(event);
    const hit = pick(x, y);
    if (hit === null) return;
    onSelect(hit);
    actions.flyToNode(hit);
    onActivate?.(hit);
  };
  const onKeyDown = (event: KeyboardEvent) => {
    const key = event.key.toLowerCase();
    if (WALK_KEYS.has(key)) {
      keys.add(key);
      event.preventDefault();
      invalidate();
    } else if (key === 'escape') {
      actions.home();
      event.preventDefault();
    } else if (key === '+' || key === '=') {
      actions.zoomAtCenter(0.8);
      event.preventDefault();
    } else if (key === '-') {
      actions.zoomAtCenter(1.25);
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
    walking: keys,
    dragging: () => drag !== null,
    hovered: () => hovered,
    dispose() {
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
    }
  };
}
