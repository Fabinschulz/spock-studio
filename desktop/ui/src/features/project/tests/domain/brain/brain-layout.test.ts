import { describe, expect, it } from 'vitest';

import { computeLayout, LAYOUT, nodeSize, startLayout } from '../../../domain/brain/brain-layout';
import { nodeIds, PROJECT_NODE_ID, type BrainGraph } from '../../../domain/brain/brain-model';
import { brain } from '../../support/brain-test-data';

const distance = (a: readonly number[], b: readonly number[]) =>
  Math.hypot(a[0]! - b[0]!, a[1]! - b[1]!, a[2]! - b[2]!);

describe('layout', () => {
  const graph = brain();

  it('dá uma posição finita a cada nó e deixa o projeto no centro', () => {
    const positions = computeLayout(graph);
    expect(positions.size).toBe(graph.nodes.length);
    for (const at of positions.values()) {
      expect(at.every(Number.isFinite)).toBe(true);
    }
    expect(positions.get(PROJECT_NODE_ID)).toEqual([0, 0, 0]);
  });

  it('é determinístico: o mesmo grafo dá as mesmas posições', () => {
    expect(computeLayout(graph)).toEqual(computeLayout(brain()));
  });

  it('converge no teto de iterações e para, em fatias', () => {
    const run = startLayout(graph);
    let slices = 0;
    while (!run.tick(40)) slices += 1;
    expect(run.done).toBe(true);
    expect(run.iterations).toBe(LAYOUT.maxIterations);
    expect(slices).toBeGreaterThan(1);
    const frozen = run.positions();
    run.tick(40);
    expect(run.positions()).toEqual(frozen);
  });

  it('é uma nuvem com volume: os nós não ficam todos no mesmo plano, para a câmera poder girar', () => {
    const depths = [...computeLayout(graph).values()].map((at) => at[2]);
    expect(Math.max(...depths) - Math.min(...depths)).toBeGreaterThan(20);
  });

  it('o arquivo fica perto do módulo dele, mais perto do que de outro módulo', () => {
    const positions = computeLayout(graph);
    const file = positions.get(nodeIds.file('src/Loja/Pedidos/Fechamento.cs'))!;
    expect(distance(file, positions.get(nodeIds.module('src/Loja'))!)).toBeLessThan(
      distance(file, positions.get(nodeIds.module('web/src'))!)
    );
  });

  it('abrir um módulo não embaralha o resto: quem já tinha posição começa dela', () => {
    const closed = brain({ modules: new Map() });
    const before = computeLayout(closed);
    const run = startLayout(graph, before);
    const start = run.positions();
    for (const [id, position] of before) expect(start.get(id)).toEqual(position);
  });

  it('o tamanho vem do grau real do nó', () => {
    const [low, high] = [nodeSize(graph.nodes[2]!, 0), nodeSize(graph.nodes[2]!, 9)];
    expect(high).toBeGreaterThan(low);
  });

  it('grafo só com o projeto não quebra', () => {
    const only: BrainGraph = {
      nodes: [graph.nodes[0]!],
      edges: [],
      linksCut: 0,
      harnessGaps: [],
      filesListedAll: true
    };
    expect(computeLayout(only).get(PROJECT_NODE_ID)).toEqual([0, 0, 0]);
  });
});
