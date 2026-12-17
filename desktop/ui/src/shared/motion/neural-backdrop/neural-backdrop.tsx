import { useEffect, useRef } from 'react';

import { createFrameGate, gsap, MOTION, tickWhileVisible } from '../motion';
import { useMotionAllowed } from '../motion-hooks';
import { useMotion } from '../use-motion';
import styles from './neural-backdrop.module.scss';
import { createField, links, pulsePosition, resizeField, stepField, type NeuralField } from './neural-field';

interface Palette {
  node: string;
  line: string;
  pulse: string;
}

interface Scene {
  field: NeuralField;
  context: CanvasRenderingContext2D;
  palette: Palette;
  intensity: number;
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

function draw({ context, field, palette, intensity }: Scene): void {
  context.clearRect(0, 0, field.width, field.height);

  context.strokeStyle = palette.line;
  context.lineWidth = 1;
  for (const link of links(field)) {
    const a = field.nodes[link.a];
    const b = field.nodes[link.b];
    if (!a || !b) continue;
    context.globalAlpha = link.strength * intensity;
    context.beginPath();
    context.moveTo(a.x, a.y);
    context.lineTo(b.x, b.y);
    context.stroke();
  }

  context.globalAlpha = intensity;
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
    context.globalAlpha = Math.sin(pulse.progress * Math.PI) * intensity;
    context.beginPath();
    context.arc(at.x, at.y, 2, 0, Math.PI * 2);
    context.fill();
  }
  context.globalAlpha = 1;
}

export interface NeuralBackdropProps {
  /** De 0 a 1: o quanto a rede aparece. 1 é a primeira abertura; o fundo de uma tela de trabalho pede bem menos. */
  intensity?: number;
  /** Teto de pontos da cena: menos pontos, menos trabalho por quadro. */
  maxNodes?: number;
  /** Teto de quadros por segundo; 0 segue o relógio do GSAP. Um ambiente lento não precisa de 60. */
  maxFps?: number;
  /** Com movimento reduzido: `still` deixa a rede parada; `off` não desenha nada (nem cria o canvas). */
  reducedMotion?: 'still' | 'off';
  /** Para a rede (por exemplo, quando a conversa começa) sem tirá-la da tela. */
  paused?: boolean;
  /** Aparece aos poucos na entrada, em vez de surgir de uma vez. */
  fadeIn?: boolean;
  className?: string;
}

/**
 * O fundo de rede: uma rede de pontos ligados, com sinais que passam de um a outro. É ambiente, não conteúdo: fica atrás de
 * tudo, não recebe foco nem clique e some para leitores de tela. Pausa com a aba escondida; com movimento reduzido aparece
 * parado (`still`) ou nem existe (`off`); em alto contraste, nem aparece.
 */
export function NeuralBackdrop({ reducedMotion = 'still', ...props }: NeuralBackdropProps) {
  const allowed = useMotionAllowed();
  if (reducedMotion === 'off' && !allowed) return null;
  return <NeuralScene {...props} />;
}

function NeuralScene({
  intensity = 1,
  maxNodes,
  maxFps = 0,
  paused = false,
  fadeIn = false,
  className
}: Omit<NeuralBackdropProps, 'reducedMotion'>) {
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const scene = useRef<Scene | null>(null);
  // A cena nasce com o que veio na montagem; depois a intensidade acompanha pelo efeito de baixo, e o teto de pontos fica.
  const initial = useRef({ intensity, maxNodes });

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
      else {
        scene.current = {
          field: createField(width, height, Math.random, initial.current.maxNodes),
          context,
          palette: readPalette(canvas),
          intensity: initial.current.intensity
        };
      }
      const ready = scene.current;
      if (ready) draw(ready);
    };

    fit();
    const observer = typeof ResizeObserver === 'undefined' ? null : new ResizeObserver(fit);
    observer?.observe(canvas);
    // O tema (claro/escuro) muda as cores sem mudar o tamanho.
    const themeObserver = new MutationObserver(() => {
      const current = scene.current;
      if (!current) return;
      current.palette = readPalette(canvas);
      draw(current);
    });
    themeObserver.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
    return () => {
      observer?.disconnect();
      themeObserver.disconnect();
      scene.current = null;
    };
  }, []);

  // A intensidade pode mudar sem recriar a cena: redesenha com o novo valor.
  useEffect(() => {
    const current = scene.current;
    if (!current) return;
    current.intensity = intensity;
    draw(current);
  }, [intensity]);

  // O movimento usa o relógio do GSAP, só com a aba à vista, e sai junto com a preferência de movimento reduzido. Pausada, a
  // rede fica parada onde estava.
  useMotion(canvasRef, () => {
    if (fadeIn && canvasRef.current) {
      gsap.from(canvasRef.current, { opacity: 0, duration: MOTION.slow, ease: MOTION.ease, clearProps: 'opacity' });
    }
    if (paused) return;
    const gate = createFrameGate(maxFps);
    const tick = (_time: number, deltaTime: number) => {
      const current = scene.current;
      const passed = gate(deltaTime);
      if (!current || passed === null) return;
      stepField(current.field, passed / 1000);
      draw(current);
    };
    return tickWhileVisible(tick);
  }, [paused, maxFps, fadeIn]);

  return <canvas ref={canvasRef} className={[styles.canvas, className].filter(Boolean).join(' ')} aria-hidden="true" />;
}
