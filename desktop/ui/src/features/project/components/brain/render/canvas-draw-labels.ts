import { nodeColor, rgb, rgba, type Rgb } from './canvas-color';
import type { DepthItem, DrawFrame } from './canvas-frame';
import type { NodeScales } from './canvas-node-scale';
import { pixelRadius } from './canvas-scene';
import { VIEW } from './canvas-view';

/** Esquerda, topo, direita e base, em pixels. */
export type Box = readonly [number, number, number, number];

export const overlaps = (box: Box, taken: readonly Box[]) =>
  taken.some((other) => box[0] < other[2] && box[2] > other[0] && box[1] < other[3] && box[3] > other[1]);

export const clip = (text: string, max: number) => (text.length > max ? `${text.slice(0, max - 1)}…` : text);

/** Uma pílula de rótulo, arredondada, com um ponto da cor do nó; devolve falso quando cobriria outra. */
function pill(frame: DrawFrame, label: string, x: number, y: number, color: Rgb, taken: Box[], lit: boolean) {
  const { ctx, colors } = frame;
  const text = rgb(colors.text);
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
  ctx.strokeStyle = rgba(lit ? color : text, lit ? 0.7 : 0.14);
  ctx.stroke();
  ctx.beginPath();
  ctx.arc(left + 13, top + h / 2, 3.5, 0, Math.PI * 2);
  ctx.fillStyle = rgba(color, 1);
  ctx.fill();
  ctx.fillStyle = rgba(text, 0.95);
  ctx.textAlign = 'left';
  ctx.textBaseline = 'middle';
  ctx.fillText(label, left + 23, top + h / 2 + 0.5);
  return true;
}

/** Se o item ganha rótulo na distância em que está: o projeto e os módulos sempre, os arquivos só de perto. */
export const labeledAtDistance = (item: DepthItem): boolean =>
  item.node.category === 'file'
    ? item.p.f >= VIEW.labelZoom
    : item.node.category === 'module' || item.node.category === 'project';

interface LabelOptions {
  fontFamily: string;
  /** Desligado, só o item sob o cursor e o escolhido têm rótulo. */
  showAll: boolean;
}

/**
 * Os rótulos, sem nunca cobrir um ao outro: o item em foco primeiro, para o dele nunca perder lugar, e depois do mais perto
 * para o mais longe, até o teto de rótulos.
 */
export function drawLabels(
  frame: DrawFrame,
  order: readonly DepthItem[],
  scales: NodeScales,
  { fontFamily, showAll }: LabelOptions
) {
  const { ctx, scene, colors, stage, selectedId, hoveredId } = frame;
  ctx.font = `500 12px ${fontFamily}`;
  const taken: Box[] = [];
  let labels = 0;
  const label = (item: DepthItem, lit: boolean) => {
    const { node, index, p } = item;
    const y = p.y - pixelRadius(scene, index, p, stage) * scales.current(node.id) - 18;
    if (pill(frame, clip(node.label, 40), p.x, y, nodeColor(node, node.id === selectedId, colors), taken, lit)) {
      labels += 1;
    }
  };
  for (const id of [hoveredId, selectedId]) {
    const item = order.find((candidate) => candidate.node.id === id);
    if (item) label(item, true);
  }
  for (let i = order.length - 1; showAll && i >= 0 && labels < VIEW.maxLabels; i -= 1) {
    const item = order[i];
    if (
      !item ||
      item.node.id === hoveredId ||
      item.node.id === selectedId ||
      !scene.model.visible.has(item.node.id) ||
      scene.model.faded?.has(item.node.id)
    )
      continue;
    if (labeledAtDistance(item)) label(item, false);
  }
}
