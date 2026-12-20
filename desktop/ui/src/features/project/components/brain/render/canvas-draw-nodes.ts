import { NODE_SHAPE, nodeMark, type NodeMark, type NodeShape } from '../../../domain/brain/brain-scene';
import { lighten, nodeColor, rgb, rgba, type Rgb } from './canvas-color';
import type { DepthItem, DrawFrame } from './canvas-frame';
import type { NodeScales } from './canvas-node-scale';
import { pixelRadius } from './canvas-scene';
import { nodeAlpha } from './canvas-view';

const TAU = Math.PI * 2;

/** O anel do item sob o cursor: 0,7 é o que ainda passa de 3:1 sobre o fundo claro (medido em `brain-contrast`). */
export const RING_HOVER_ALPHA = 0.7;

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

/**
 * A marca do estado, no canto do nó: um disco com exclamação para violação e um relógio para desatualizado. A cor do alerta sozinha
 * não basta (WCAG 1.4.1), e a marca é a mesma da legenda.
 */
export function drawMark(
  ctx: CanvasRenderingContext2D,
  mark: NodeMark,
  x: number,
  y: number,
  tone: Rgb,
  ink: Rgb,
  alpha: number
) {
  const size = 5.5;
  ctx.save();
  ctx.lineCap = 'round';
  ctx.beginPath();
  ctx.arc(x, y, size, 0, TAU);
  if (mark === 'alert') {
    ctx.fillStyle = rgba(tone, alpha);
    ctx.fill();
    ctx.strokeStyle = rgba(ink, alpha);
    ctx.lineWidth = 1.6;
    ctx.beginPath();
    ctx.moveTo(x, y - 3);
    ctx.lineTo(x, y + 0.6);
    ctx.stroke();
    ctx.beginPath();
    ctx.arc(x, y + 2.7, 0.4, 0, TAU);
    ctx.stroke();
  } else {
    ctx.fillStyle = rgba(ink, alpha);
    ctx.fill();
    ctx.strokeStyle = rgba(tone, alpha);
    ctx.lineWidth = 1.5;
    ctx.stroke();
    ctx.beginPath();
    ctx.moveTo(x, y - 3);
    ctx.lineTo(x, y);
    ctx.lineTo(x + 2.2, y + 1.4);
    ctx.stroke();
  }
  ctx.restore();
}

/** Pinta os nós na ordem dada; devolve se algum ainda está crescendo ou encolhendo, para o laço pedir outro quadro. */
export function drawNodes(frame: DrawFrame, order: readonly DepthItem[], scales: NodeScales): boolean {
  const { ctx, scene, colors, stage, k, selectedId, hoveredId, floor } = frame;
  let animating = false;
  for (const { node, index, p } of order) {
    const chosen = node.id === selectedId;
    const hovered = node.id === hoveredId;
    const scale = scales.step(node.id, chosen, hovered);
    animating ||= scale.moving;
    const radius = pixelRadius(scene, index, p, stage) * scale.value * (0.25 + 0.75 * k);
    // O item escolhido é o foco da tela: não esmaece com a profundidade, e a cor da seleção (teal) só passa de 3:1 no tema claro opaca.
    const alpha = chosen ? 1 : nodeAlpha(scene.model, node.id, p, floor);
    drawNode(
      ctx,
      p.x,
      p.y,
      radius,
      nodeColor(node, chosen, colors),
      alpha,
      chosen ? 1 : hovered ? 0.6 : 0,
      NODE_SHAPE[node.category]
    );
    // O estado aparece também no item escolhido: a cor dele vira a da seleção, e a marca continua dizendo o que o Spock sabe.
    const mark = nodeMark(node);
    if (mark !== null) {
      const tone = mark === 'alert' ? colors.danger : colors.warning;
      drawMark(ctx, mark, p.x + radius * 0.8 + 3, p.y - radius * 0.8 - 3, rgb(tone), rgb(colors.background), alpha);
    }
    if (chosen || hovered) {
      ctx.beginPath();
      ctx.arc(p.x, p.y, radius + 4, 0, TAU);
      ctx.strokeStyle = rgba(rgb(colors.text), chosen ? 0.9 : RING_HOVER_ALPHA);
      ctx.lineWidth = 1.25;
      ctx.stroke();
    }
  }
  return animating;
}
