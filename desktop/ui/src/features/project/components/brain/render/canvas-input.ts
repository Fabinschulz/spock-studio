import { orbit, zoomAt, type BrainCamera } from './brain-camera';
import { VIEW } from './canvas-view';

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
}

export interface CanvasInput {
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

/**
 * Os ouvintes do canvas, todos de ponteiro: arrastar gira, a roda aproxima, o clique escolhe e o duplo clique voa. O canvas não recebe
 * foco, então teclado e leitor de tela usam a lista, a tabela e os botões da câmera.
 */
export function attachCanvasInput(actions: InputActions): CanvasInput {
  const { canvas, camera, pick, invalidate, onSelect, onActivate } = actions;
  let hovered: string | null = null;
  let drag: Drag | null = null;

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
  const onVisibility = () => invalidate();

  canvas.addEventListener('wheel', onWheel, { passive: false });
  canvas.addEventListener('pointerdown', onPointerDown);
  canvas.addEventListener('pointermove', onPointerMove);
  canvas.addEventListener('pointerup', onPointerUp);
  canvas.addEventListener('pointerleave', onPointerLeave);
  canvas.addEventListener('dblclick', onDoubleClick);
  document.addEventListener('visibilitychange', onVisibility);

  return {
    dragging: () => drag !== null,
    hovered: () => hovered,
    dispose() {
      canvas.removeEventListener('wheel', onWheel);
      canvas.removeEventListener('pointerdown', onPointerDown);
      canvas.removeEventListener('pointermove', onPointerMove);
      canvas.removeEventListener('pointerup', onPointerUp);
      canvas.removeEventListener('pointerleave', onPointerLeave);
      canvas.removeEventListener('dblclick', onDoubleClick);
      document.removeEventListener('visibilitychange', onVisibility);
    }
  };
}
