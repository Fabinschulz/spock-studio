import { NODE_SHAPE, type NodeShape } from '../../../domain/brain/brain-scene';
import { lighten, nodeColor, rgb, rgba, type Rgb } from './canvas-color';
import type { DepthItem, DrawFrame } from './canvas-frame';
import type { NodeScales } from './canvas-node-scale';
import { pixelRadius } from './canvas-scene';
import { nodeAlpha } from './canvas-view';

const TAU = Math.PI * 2;

/** O contorno do nó pela forma da categoria; o círculo é o padrão e o mais barato. */
function shapePath(ctx: CanvasRenderingContext2D, shape: NodeShape, x: number, y: number, radius: number) {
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
function drawNode(
  ctx: CanvasRenderingContext2D,
  x: number,
  y: number,
  radius: number,
  color: Rgb,
  alpha: number,
  halo: number,
  shape: NodeShape
) {
  if (halo > 0) {
    const glow = ctx.createRadialGradient(x, y, radius * 0.6, x, y, radius * 3.4);
    glow.addColorStop(0, rgba(color, 0.28 * alpha * halo));
    glow.addColorStop(1, rgba(color, 0));
    ctx.beginPath();
    ctx.arc(x, y, radius * 3.4, 0, TAU);
    ctx.fillStyle = glow;
    ctx.fill();
  }
  shapePath(ctx, shape, x, y, radius);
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

/** Pinta os nós na ordem dada; devolve se algum ainda está crescendo ou encolhendo, para o laço pedir outro quadro. */
export function drawNodes(frame: DrawFrame, order: readonly DepthItem[], scales: NodeScales): boolean {
  const { ctx, scene, colors, stage, k, selectedId, hoveredId } = frame;
  let animating = false;
  for (const { node, index, p } of order) {
    const chosen = node.id === selectedId;
    const hovered = node.id === hoveredId;
    const scale = scales.step(node.id, chosen, hovered);
    animating ||= scale.moving;
    const radius = pixelRadius(scene, index, p, stage) * scale.value * (0.25 + 0.75 * k);
    drawNode(
      ctx,
      p.x,
      p.y,
      radius,
      nodeColor(node, chosen, colors),
      nodeAlpha(scene.model, node.id, p),
      chosen ? 1 : hovered ? 0.6 : 0,
      NODE_SHAPE[node.category]
    );
    if (chosen || hovered) {
      ctx.beginPath();
      ctx.arc(p.x, p.y, radius + 4, 0, TAU);
      ctx.strokeStyle = rgba(rgb(colors.text), chosen ? 0.8 : 0.45);
      ctx.lineWidth = 1.25;
      ctx.stroke();
    }
  }
  return animating;
}
