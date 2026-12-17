/**
 * A geometria da rede neural do fundo, sem desenho nem relógio: pontos que derivam devagar, ligados quando estão perto, e
 * sinais que percorrem uma ligação de ponta a ponta. Quem desenha e quem dá o tempo é o `NeuralBackdrop`.
 */

export interface NeuralNode {
  x: number;
  y: number;
  vx: number;
  vy: number;
  radius: number;
}

/** Um sinal indo de um ponto a outro; `progress` vai de 0 a 1. */
export interface NeuralPulse {
  from: number;
  to: number;
  progress: number;
}

export interface NeuralLink {
  a: number;
  b: number;
  /** 1 com os pontos juntos, 0 no limite da distância: a linha some aos poucos em vez de piscar. */
  strength: number;
}

export interface NeuralField {
  width: number;
  height: number;
  nodes: NeuralNode[];
  pulses: NeuralPulse[];
  /** Tempo até o próximo sinal, em segundos. */
  nextPulseIn: number;
  /** Teto de pontos desta cena: um fundo mais discreto pede menos pontos, e menos pontos é menos trabalho por quadro. */
  maxNodes: number;
}

type Random = () => number;

// Densidade baixa de propósito: o fundo é ambiente, e menos pontos também é menos trabalho por quadro.
const AREA_PER_NODE = 16_000;
const MIN_NODES = 14;
const MAX_NODES = 64;
const LINK_DISTANCE = 150;
const SPEED = 10; // px/s
const PULSE_SPEED = 0.9; // ligações por segundo
const MAX_PULSES = 4;
const PULSE_INTERVAL = 1.1; // s

export function nodeCount(width: number, height: number, maxNodes: number = MAX_NODES): number {
  const count = Math.round((width * height) / AREA_PER_NODE);
  const ceiling = Math.min(MAX_NODES, Math.max(1, Math.floor(maxNodes)));
  return Math.min(ceiling, Math.max(Math.min(MIN_NODES, ceiling), count));
}

function createNode(width: number, height: number, random: Random): NeuralNode {
  const angle = random() * Math.PI * 2;
  const speed = SPEED * (0.4 + random() * 0.6);
  return {
    x: random() * width,
    y: random() * height,
    vx: Math.cos(angle) * speed,
    vy: Math.sin(angle) * speed,
    radius: 1 + random() * 1.4
  };
}

export function createField(
  width: number,
  height: number,
  random: Random = Math.random,
  maxNodes: number = MAX_NODES
): NeuralField {
  const nodes = Array.from({ length: nodeCount(width, height, maxNodes) }, () => createNode(width, height, random));
  return { width, height, nodes, pulses: [], nextPulseIn: PULSE_INTERVAL, maxNodes };
}

/** A janela mudou de tamanho: os pontos acompanham na proporção e a quantidade segue a nova área, sem recomeçar a cena. */
export function resizeField(field: NeuralField, width: number, height: number, random: Random = Math.random): void {
  if (field.width > 0 && field.height > 0) {
    const sx = width / field.width;
    const sy = height / field.height;
    for (const node of field.nodes) {
      node.x *= sx;
      node.y *= sy;
    }
  }
  field.width = width;
  field.height = height;
  const target = nodeCount(width, height, field.maxNodes);
  while (field.nodes.length < target) field.nodes.push(createNode(width, height, random));
  if (field.nodes.length > target) {
    field.nodes.length = target;
    field.pulses = field.pulses.filter((pulse) => pulse.from < target && pulse.to < target);
  }
}

export function links(field: NeuralField): NeuralLink[] {
  const result: NeuralLink[] = [];
  const { nodes } = field;
  for (let a = 0; a < nodes.length; a++) {
    for (let b = a + 1; b < nodes.length; b++) {
      const strength = linkStrength(nodes[a]!, nodes[b]!);
      if (strength > 0) result.push({ a, b, strength });
    }
  }
  return result;
}

function linkStrength(a: NeuralNode, b: NeuralNode): number {
  const distance = Math.hypot(a.x - b.x, a.y - b.y);
  return distance >= LINK_DISTANCE ? 0 : 1 - distance / LINK_DISTANCE;
}

/** Avança `dt` segundos: os pontos derivam e rebatem na borda; os sinais andam e, quando chegam, dão lugar a outros. */
export function stepField(field: NeuralField, dt: number, random: Random = Math.random): void {
  // Uma aba que volta do segundo plano entrega um dt enorme: sem o teto, os pontos saltariam.
  const step = Math.min(dt, 0.05);
  for (const node of field.nodes) {
    node.x += node.vx * step;
    node.y += node.vy * step;
    if (node.x < 0 || node.x > field.width) {
      node.vx *= -1;
      node.x = Math.min(field.width, Math.max(0, node.x));
    }
    if (node.y < 0 || node.y > field.height) {
      node.vy *= -1;
      node.y = Math.min(field.height, Math.max(0, node.y));
    }
  }

  field.pulses = field.pulses.filter((pulse) => {
    pulse.progress += step * PULSE_SPEED;
    const from = field.nodes[pulse.from];
    const to = field.nodes[pulse.to];
    // O sinal morre com a ligação: se os pontos se afastaram, não há mais por onde ele andar.
    return pulse.progress < 1 && from !== undefined && to !== undefined && linkStrength(from, to) > 0;
  });

  field.nextPulseIn -= step;
  if (field.nextPulseIn <= 0) {
    field.nextPulseIn = PULSE_INTERVAL * (0.6 + random() * 0.8);
    if (field.pulses.length < MAX_PULSES) {
      const available = links(field).filter((link) => link.strength > 0.35);
      const link = available[Math.floor(random() * available.length)];
      if (link) {
        const forward = random() < 0.5;
        field.pulses.push({ from: forward ? link.a : link.b, to: forward ? link.b : link.a, progress: 0 });
      }
    }
  }
}

export function pulsePosition(field: NeuralField, pulse: NeuralPulse): { x: number; y: number } | null {
  const from = field.nodes[pulse.from];
  const to = field.nodes[pulse.to];
  if (!from || !to) return null;
  return { x: from.x + (to.x - from.x) * pulse.progress, y: from.y + (to.y - from.y) * pulse.progress };
}
