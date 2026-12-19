import { project, type BrainCamera } from './brain-camera';
import { pixelRadius, pointOf, type CanvasScene, type Stage } from './canvas-scene';

/** O nó visível mais perto do ponto da tela, dentro do alcance dele (ao menos 9 px), ou nulo. `k` é o progresso da entrada. */
export function pickNode(
  scene: CanvasScene,
  camera: BrainCamera,
  k: number,
  stage: Stage,
  x: number,
  y: number
): string | null {
  let best: string | null = null;
  let bestDistance = Infinity;
  scene.nodes.forEach((node, index) => {
    if (!scene.model.visible.has(node.id)) return;
    const p = project(camera, pointOf(scene, index, k), stage.width, stage.height);
    if (p.off) return;
    const reach = Math.max(9, pixelRadius(scene, index, p, stage) + 4);
    const d = (p.x - x) ** 2 + (p.y - y) ** 2;
    if (d < reach * reach && d < bestDistance) {
      bestDistance = d;
      best = node.id;
    }
  });
  return best;
}
