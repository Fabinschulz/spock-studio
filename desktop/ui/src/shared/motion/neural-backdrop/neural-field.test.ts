import { describe, expect, it } from 'vitest';

import { createField, links, nodeCount, pulsePosition, resizeField, stepField } from './neural-field';

// Sequência fixa: a cena é a mesma a cada execução.
function seeded(seed = 7) {
  let state = seed;
  return () => {
    state = (state * 16807) % 2147483647;
    return (state - 1) / 2147483646;
  };
}

describe('rede neural do fundo', () => {
  it('a quantidade de pontos acompanha a área, com piso e teto', () => {
    expect(nodeCount(200, 200)).toBe(14);
    expect(nodeCount(1280, 800)).toBe(64);
    expect(nodeCount(4000, 3000)).toBe(64);
    expect(nodeCount(800, 600)).toBe(30);
  });

  it('o teto de pontos da cena vale na criação e ao redimensionar', () => {
    expect(nodeCount(1280, 800, 26)).toBe(26);
    expect(nodeCount(200, 200, 8)).toBe(8);
    const field = createField(1280, 800, seeded(), 26);
    expect(field.nodes).toHaveLength(26);

    resizeField(field, 2000, 1400, seeded());
    expect(field.nodes).toHaveLength(26);
  });

  it('os pontos nascem dentro da tela e continuam dentro depois de andar', () => {
    const random = seeded();
    const field = createField(800, 600, random);
    for (let i = 0; i < 600; i++) stepField(field, 1 / 60, random);
    for (const node of field.nodes) {
      expect(node.x).toBeGreaterThanOrEqual(0);
      expect(node.x).toBeLessThanOrEqual(800);
      expect(node.y).toBeGreaterThanOrEqual(0);
      expect(node.y).toBeLessThanOrEqual(600);
    }
  });

  it('um intervalo enorme (aba que volta) não faz os pontos saltarem', () => {
    const field = createField(800, 600, seeded());
    const before = field.nodes.map((node) => ({ x: node.x, y: node.y }));
    stepField(field, 30, seeded());
    field.nodes.forEach((node, index) => {
      expect(Math.abs(node.x - before[index]!.x)).toBeLessThan(1);
      expect(Math.abs(node.y - before[index]!.y)).toBeLessThan(1);
    });
  });

  it('liga só pontos próximos, mais forte quanto mais perto', () => {
    const field = createField(400, 400, seeded());
    field.nodes = [
      { x: 0, y: 0, vx: 0, vy: 0, radius: 1 },
      { x: 30, y: 0, vx: 0, vy: 0, radius: 1 },
      { x: 120, y: 0, vx: 0, vy: 0, radius: 1 },
      { x: 400, y: 400, vx: 0, vy: 0, radius: 1 }
    ];
    const found = links(field);
    expect(found.map(({ a, b }) => [a, b])).toEqual([
      [0, 1],
      [0, 2],
      [1, 2]
    ]);
    expect(found[0]!.strength).toBeGreaterThan(found[1]!.strength);
  });

  it('solta sinais pelas ligações, sem passar do limite, e cada um anda do início ao fim', () => {
    const random = seeded(3);
    const field = createField(600, 400, random);
    let most = 0;
    for (let i = 0; i < 60 * 20; i++) {
      stepField(field, 1 / 60, random);
      most = Math.max(most, field.pulses.length);
      for (const pulse of field.pulses) {
        expect(pulse.progress).toBeGreaterThanOrEqual(0);
        expect(pulse.progress).toBeLessThan(1);
        expect(pulsePosition(field, pulse)).not.toBeNull();
      }
    }
    expect(most).toBeGreaterThan(0);
    expect(most).toBeLessThanOrEqual(4);
  });

  it('mudar o tamanho mantém a cena na proporção e ajusta a quantidade', () => {
    const random = seeded();
    const field = createField(800, 600, random);
    const first = { ...field.nodes[0]! };
    resizeField(field, 400, 300, random);
    expect(field.nodes).toHaveLength(nodeCount(400, 300));
    expect(field.nodes[0]!.x).toBeCloseTo(first.x / 2);
    expect(field.nodes[0]!.y).toBeCloseTo(first.y / 2);
    resizeField(field, 1600, 900, random);
    expect(field.nodes).toHaveLength(nodeCount(1600, 900));
  });
});
