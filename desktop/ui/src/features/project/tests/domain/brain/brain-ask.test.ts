import { describe, expect, it } from 'vitest';

import { ASK_NEIGHBORS, ASK_TEXT_MAX, askText } from '../../../domain/brain/brain-ask';
import { indexGraph } from '../../../domain/brain/brain-graph';
import { nodeIds, PROJECT_NODE_ID, type BrainEdge, type BrainNode } from '../../../domain/brain/brain-model';
import { brain, registry, sources } from '../../support/brain-test-data';
import { buildBrainGraph } from '../../../domain/brain/brain-adapter';

const FECHAMENTO = 'src/Loja/Pedidos/Fechamento.cs';
const textOf = (graph = brain(), id: string) => {
  const index = indexGraph(graph);
  const node = index.byId.get(id);
  if (!node) throw new Error(`sem nó ${id}`);
  return askText(index, node);
};

const node = (id: string, overrides: Partial<BrainNode> = {}): BrainNode => ({
  id,
  category: 'file',
  label: id,
  detail: id.replace(/^[a-z]+:/, ''),
  parentId: PROJECT_NODE_ID,
  degree: 0,
  evidence: null,
  indexedAt: null,
  outdated: false,
  gaps: [],
  file: { language: 'csharp', test: false, unmapped: false, state: 'indexed' },
  module: null,
  harness: null,
  text: null,
  origin: null,
  ...overrides
});

const edge = (source: string, target: string, kind: BrainEdge['kind'] = 'uses'): BrainEdge => ({
  id: `${source}>${target}:${kind}`,
  source,
  target,
  kind,
  proof: 'detected',
  count: 1
});

const graphOf = (nodes: BrainNode[], edges: BrainEdge[]) => ({
  nodes,
  edges,
  linksCut: 0,
  harnessGaps: [],
  filesListedAll: true
});

describe('texto da pergunta sobre uma região', () => {
  it('módulo: caminho, quantos arquivos, o que o mapa liga a ele e a ressalva', () => {
    const text = textOf(brain(), nodeIds.module('tests'));
    expect(text).toContain('Sobre o módulo `tests` (1 arquivo no índice).');
    expect(text).toContain(
      'O mapa do Spock liga este foco a: testa `src/Loja`, testa `src/Loja/Pedidos/Fechamento.cs`.'
    );
    expect(text).toContain('O mapa só enxerga importações, usos e testes');
    expect(text?.endsWith('Minha pergunta: ')).toBe(true);
  });

  it('arquivo: o que ele usa vem antes de quem o usa', () => {
    const text = textOf(brain(), nodeIds.file(FECHAMENTO));
    expect(text).toContain('Sobre o arquivo `src/Loja/Pedidos/Fechamento.cs` (csharp).');
    expect(text).toContain('liga este foco a: usa `src/Loja/Frete/Tabela.cs`, é testado por `tests`.');
  });

  it('nó sem relação diz isso, e diz por que quando a linguagem não tem extrator', () => {
    expect(textOf(brain(), nodeIds.module('legado'))).toContain('não tem relação mapeada para este foco.');
    const lone = node('file:a/solto.xyz', { file: { language: 'xyz', test: false, unmapped: true, state: 'indexed' } });
    const text = askText(indexGraph(graphOf([node(PROJECT_NODE_ID, { category: 'project' }), lone], [])), lone);
    expect(text).toContain('não tem relação mapeada para este foco. Não há extrator para xyz.');
  });

  it('conhecimento aprovado: lista só onde está ancorado, sem o título nem o texto dele', () => {
    const entry = {
      ...registry.find((item) => item.state === 'valid')!,
      title: 'TITULO-SIGILOSO',
      text: 'SEGREDO-FALSO'
    };
    const graph = buildBrainGraph(
      sources({
        registry: [
          {
            ...entry,
            anchors: [
              { path: FECHAMENTO, hash: null },
              { path: 'web/src/App.tsx', hash: null }
            ]
          }
        ]
      })
    );
    const text = textOf(graph, nodeIds.knowledge(entry.id));
    expect(text).toContain('Ele está ancorado em: `src/Loja/Pedidos/Fechamento.cs`, `web/src`.');
    expect(text).not.toContain('TITULO-SIGILOSO');
    expect(text).not.toContain('SEGREDO-FALSO');
  });

  it('o que não tem região não ganha texto', () => {
    const index = indexGraph(brain());
    for (const category of ['project', 'decision', 'shared', 'external'] as const) {
      for (const candidate of index.graph.nodes.filter((item) => item.category === category)) {
        expect(askText(index, candidate)).toBeNull();
      }
    }
    // Conhecimento cuja âncora o mapa não conhece não tem onde se apoiar.
    const orphan = {
      ...registry.find((item) => item.state === 'valid')!,
      anchors: [{ path: 'fora/de/tudo.cs', hash: null }]
    };
    expect(textOf(buildBrainGraph(sources({ registry: [orphan] })), nodeIds.knowledge(orphan.id))).toBeNull();
  });

  it('passa de oito vizinhos: corta em oito, na ordem, e diz quantos ficaram de fora', () => {
    const ids = Array.from({ length: 12 }, (_, i) => `file:src/dep${String(i).padStart(2, '0')}.cs`);
    const hub = node('file:src/hub.cs');
    const graph = graphOf(
      [node(PROJECT_NODE_ID, { category: 'project' }), hub, ...ids.map((id) => node(id))],
      ids.map((id) => edge(hub.id, id))
    );
    const text = askText(indexGraph(graph), hub)!;
    expect(text).toContain('`src/dep00.cs`');
    expect(text).toContain(`\`src/dep${String(ASK_NEIGHBORS - 1).padStart(2, '0')}.cs\``);
    expect(text).not.toContain(`src/dep${String(ASK_NEIGHBORS).padStart(2, '0')}.cs`);
    expect(text).toContain(`e mais ${12 - ASK_NEIGHBORS}.`);
  });

  it('nunca passa do teto, mesmo com caminhos enormes', () => {
    const long = (i: number) => `file:${'pasta/'.repeat(60)}${i}.cs`;
    const hub = node(`file:${'pasta/'.repeat(60)}hub.cs`);
    const others = Array.from({ length: 10 }, (_, i) => node(long(i)));
    const graph = graphOf(
      [node(PROJECT_NODE_ID, { category: 'project' }), hub, ...others],
      others.map((other) => edge(hub.id, other.id))
    );
    const text = askText(indexGraph(graph), hub)!;
    expect(text.length).toBeLessThanOrEqual(ASK_TEXT_MAX);
    expect(text).toMatch(/e mais \d+\.|que não cabem aqui\./);
  });
});
