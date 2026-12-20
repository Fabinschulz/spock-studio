import { rgb, rgba } from './canvas-color';
import type { DrawFrame } from './canvas-frame';
import type { EdgeGroup } from './canvas-scene';
import { VIEW } from './canvas-view';

// O traço (espessura e pontilhado) diz o tipo da ligação; a opacidade só separa quem está em foco, e nunca cai abaixo do piso de contraste.
export const EDGE_STYLE: Record<EdgeGroup, { alpha: number; width: number; dash: readonly number[] }> = {
  structure: { alpha: 0.7, width: 0.8, dash: [] },
  detected: { alpha: 0.85, width: 0.9, dash: [] },
  declared: { alpha: 0.9, width: 1, dash: [6, 4] },
  broken: { alpha: 0.8, width: 1, dash: [1.5, 4] },
  linked: { alpha: 0.95, width: 1.5, dash: [] }
};

/** A opacidade final do traço de um grupo: recuado quando algo está escolhido, mas não abaixo do piso. */
export const edgeAlpha = (group: EdgeGroup, receded: boolean, floor: number): number =>
  Math.max(floor, EDGE_STYLE[group].alpha * (receded ? 0.55 : 1));

/** Um traço por grupo de ligação, com curva suave; as do item escolhido ganham um halo e as demais recuam. */
export function drawEdges({ ctx, scene, colors, projected, selectedId, floor }: DrawFrame) {
  for (const [group, pairs] of scene.edges) {
    const style = EDGE_STYLE[group];
    // Com algo escolhido, o resto da rede recua para a relação dele aparecer.
    const receded = selectedId !== null && group !== 'linked';
    const color = rgb(group === 'linked' ? colors.accent : colors.neutral);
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
    ctx.strokeStyle = rgba(color, edgeAlpha(group, receded, floor));
    ctx.lineWidth = style.width;
    ctx.stroke();
  }
  ctx.setLineDash([]);
}
