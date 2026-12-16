import { gsap, useMotion } from '@/shared/motion';
import { useEffect, useRef } from 'react';

import styles from './neural-backdrop.module.scss';
import { createField, links, pulsePosition, resizeField, stepField, type NeuralField } from './neural-field';

interface Palette {
  node: string;
  line: string;
  pulse: string;
}

// O canvas não lê variável de CSS: as cores vêm dos tokens do tema, lidas do próprio elemento.
function readPalette(element: HTMLElement): Palette {
  const style = getComputedStyle(element);
  return {
    node: style.getPropertyValue('--color-ambient-node').trim() || 'transparent',
    line: style.getPropertyValue('--color-ambient-line').trim() || 'transparent',
    pulse: style.getPropertyValue('--color-ambient-pulse').trim() || 'transparent'
  };
}

function draw(context: CanvasRenderingContext2D, field: NeuralField, palette: Palette): void {
  context.clearRect(0, 0, field.width, field.height);

  context.strokeStyle = palette.line;
  context.lineWidth = 1;
  for (const link of links(field)) {
    const a = field.nodes[link.a];
    const b = field.nodes[link.b];
    if (!a || !b) continue;
    context.globalAlpha = link.strength;
    context.beginPath();
    context.moveTo(a.x, a.y);
    context.lineTo(b.x, b.y);
    context.stroke();
  }

  context.globalAlpha = 1;
  context.fillStyle = palette.node;
  for (const node of field.nodes) {
    context.beginPath();
    context.arc(node.x, node.y, node.radius, 0, Math.PI * 2);
    context.fill();
  }

  context.fillStyle = palette.pulse;
  for (const pulse of field.pulses) {
    const at = pulsePosition(field, pulse);
    if (!at) continue;
    // Acende no meio do caminho e apaga ao chegar: o sinal nasce e some sem estalo.
    context.globalAlpha = Math.sin(pulse.progress * Math.PI);
    context.beginPath();
    context.arc(at.x, at.y, 2, 0, Math.PI * 2);
    context.fill();
  }
  context.globalAlpha = 1;
}

/**
 * O fundo da primeira abertura: uma rede de pontos ligados, com sinais que passam de um a outro. É ambiente, não conteúdo:
 * fica atrás de tudo, não recebe foco nem clique e some para leitores de tela. Com movimento reduzido a rede aparece parada;
 * em alto contraste, nem aparece.
 */
export function NeuralBackdrop() {
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const scene = useRef<{ field: NeuralField; context: CanvasRenderingContext2D; palette: Palette } | null>(null);

  // A cena e o tamanho valem com ou sem movimento: parada, a rede ainda ambienta a tela.
  useEffect(() => {
    const canvas = canvasRef.current;
    const context = canvas?.getContext('2d');
    if (!canvas || !context) return;

    const fit = () => {
      const { width, height } = canvas.getBoundingClientRect();
      const ratio = Math.min(window.devicePixelRatio || 1, 2);
      canvas.width = Math.round(width * ratio);
      canvas.height = Math.round(height * ratio);
      context.setTransform(ratio, 0, 0, ratio, 0, 0);
      const current = scene.current;
      if (current) resizeField(current.field, width, height);
      else scene.current = { field: createField(width, height), context, palette: readPalette(canvas) };
      const ready = scene.current;
      if (ready) draw(ready.context, ready.field, ready.palette);
    };

    fit();
    const observer = typeof ResizeObserver === 'undefined' ? null : new ResizeObserver(fit);
    observer?.observe(canvas);
    // O tema (claro/escuro) muda as cores sem mudar o tamanho.
    const themeObserver = new MutationObserver(() => {
      const current = scene.current;
      if (!current) return;
      current.palette = readPalette(canvas);
      draw(current.context, current.field, current.palette);
    });
    themeObserver.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
    return () => {
      observer?.disconnect();
      themeObserver.disconnect();
      scene.current = null;
    };
  }, []);

  // O movimento usa o relógio do GSAP: pausa com a aba escondida e sai junto com a preferência de movimento reduzido.
  useMotion(canvasRef, () => {
    const tick = (_time: number, deltaTime: number) => {
      const current = scene.current;
      if (!current) return;
      stepField(current.field, deltaTime / 1000);
      draw(current.context, current.field, current.palette);
    };
    gsap.ticker.add(tick);
    return () => gsap.ticker.remove(tick);
  });

  return <canvas ref={canvasRef} className={styles.canvas} aria-hidden="true" />;
}
