import type { BrainNode } from '../../../domain/brain/brain-model';
import type { Projected } from './brain-camera';
import type { BrainPalette } from './brain-renderer';
import type { CanvasScene, Stage } from './canvas-scene';

/** O que cada etapa do desenho precisa saber do quadro em curso. */
export interface DrawFrame {
  ctx: CanvasRenderingContext2D;
  scene: CanvasScene;
  colors: BrainPalette;
  stage: Stage;
  /** Cada nó já projetado na tela, na ordem de `scene.nodes`. */
  projected: Projected[];
  /** Progresso da animação de entrada, de 0 a 1. */
  k: number;
  selectedId: string | null;
  hoveredId: string | null;
  /** A opacidade mínima do que está ativo: o piso de contraste, ou 1 com `prefers-contrast: more` e cores forçadas. */
  floor: number;
}

export interface DepthItem {
  node: BrainNode;
  index: number;
  p: Projected;
}

/** Os nós à vista, do mais longe para o mais perto: o que está na frente é pintado por último. */
export function depthOrder(scene: CanvasScene, projected: readonly Projected[]): DepthItem[] {
  return scene.nodes
    .map((node, index) => ({ node, index, p: projected[index] as Projected }))
    .filter((item) => !item.p.off)
    .sort((a, b) => b.p.zc - a.p.zc);
}
