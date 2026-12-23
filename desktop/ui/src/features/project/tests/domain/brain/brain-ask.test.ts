import { describe, expect, it } from 'vitest';

import { buildBrainGraph } from '../../../domain/brain/brain-adapter';
import { askRegion } from '../../../domain/brain/brain-ask';
import { indexGraph } from '../../../domain/brain/brain-graph';
import { nodeIds } from '../../../domain/brain/brain-model';
import { brain, registry, sources } from '../../support/brain-test-data';

const FECHAMENTO = 'src/Loja/Pedidos/Fechamento.cs';

const regionOf = (graph = brain(), id: string) => {
  const index = indexGraph(graph);
  const node = index.byId.get(id);
  if (!node) throw new Error(`sem nó ${id}`);
  return askRegion(index, node);
};

const valid = () => registry.find((item) => item.state === 'valid')!;

describe('região da pergunta', () => {
  it('arquivo vai pelo caminho e módulo pelo id que o mapa usa', () => {
    expect(regionOf(brain(), nodeIds.file(FECHAMENTO))).toEqual({ kind: 'file', target: FECHAMENTO });
    expect(regionOf(brain(), nodeIds.module('src/Loja'))).toEqual({ kind: 'module', target: 'src/Loja' });
  });

  it('conhecimento vai pelo id, sem título nem texto', () => {
    const entry = { ...valid(), title: 'TITULO-SIGILOSO', text: 'SEGREDO-FALSO' };
    const graph = buildBrainGraph(sources({ registry: [{ ...entry, anchors: [{ path: FECHAMENTO, hash: null }] }] }));

    expect(regionOf(graph, nodeIds.knowledge(entry.id))).toEqual({ kind: 'knowledge', target: entry.id });
  });

  it('o que não tem região não ganha pergunta', () => {
    const index = indexGraph(brain());
    for (const category of ['project', 'decision', 'shared', 'external', 'harness'] as const) {
      for (const candidate of index.graph.nodes.filter((item) => item.category === category)) {
        expect(askRegion(index, candidate)).toBeNull();
      }
    }
    // Conhecimento cuja âncora o mapa não conhece não tem onde se apoiar.
    const orphan = { ...valid(), anchors: [{ path: 'fora/de/tudo.cs', hash: null }] };
    expect(regionOf(buildBrainGraph(sources({ registry: [orphan] })), nodeIds.knowledge(orphan.id))).toBeNull();
  });
});
