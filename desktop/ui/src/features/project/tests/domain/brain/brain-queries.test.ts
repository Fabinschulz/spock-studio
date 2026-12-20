import { describe, expect, it } from 'vitest';

import { applyFilters, isFiltering, NO_FILTERS } from '../../../domain/brain/brain-filters';
import { ancestorsOf, indexGraph, linksOf } from '../../../domain/brain/brain-graph';
import { impactOf } from '../../../domain/brain/brain-impact';
import { brainIndicators, brainSummary } from '../../../domain/brain/brain-indicators';
import { alertCounts } from '../../../domain/brain/brain-scene';
import {
  nodeIds,
  PROJECT_NODE_ID,
  type BrainEdge,
  type BrainGraph,
  type BrainNode
} from '../../../domain/brain/brain-model';
import { searchBrain } from '../../../domain/brain/brain-search';
import { brain, knowledge, map, registry } from '../../support/brain-test-data';

const FECHAMENTO = nodeIds.file('src/Loja/Pedidos/Fechamento.cs');
const TABELA = nodeIds.file('src/Loja/Frete/Tabela.cs');

describe('busca', () => {
  it('acha pelo nome, sem acento nem caixa, e põe o nome antes do caminho', () => {
    const found = searchBrain(brain(), 'FECHAMENTO');
    expect(found[0]?.id).toBe(FECHAMENTO);
  });

  it('acha pelo caminho e pela categoria', () => {
    expect(searchBrain(brain(), 'pedidos/fech').map((node) => node.id)).toContain(FECHAMENTO);
    expect(searchBrain(brain(), 'decisao').every((node) => node.category === 'decision')).toBe(true);
  });

  it('todas as palavras precisam aparecer', () => {
    expect(searchBrain(brain(), 'fechamento inexistente')).toEqual([]);
  });

  it('busca vazia não devolve o grafo inteiro', () => {
    expect(searchBrain(brain(), '   ')).toEqual([]);
  });
});

describe('grafo indexado', () => {
  const index = indexGraph(brain());

  it('as relações do nó deixam de fora a estrutura de pastas', () => {
    const links = linksOf(index, FECHAMENTO);
    expect(links.out.map((link) => link.node.id)).toEqual([TABELA]);
    expect(links.in.map((link) => link.node.id)).toEqual([nodeIds.module('tests')]);
  });

  it('os ancestrais vão do projeto ao pai do nó', () => {
    expect(ancestorsOf(index, FECHAMENTO).map((node) => node.id)).toEqual([
      PROJECT_NODE_ID,
      nodeIds.module('src/Loja')
    ]);
  });
});

describe('filtros', () => {
  const index = indexGraph(brain());

  it('sem filtro, tudo passa e nada é escondido', () => {
    expect(isFiltering(NO_FILTERS)).toBe(false);
    const result = applyFilters(index, NO_FILTERS, null);
    expect(result.matching.size).toBe(result.total);
  });

  it('categoria esconde o resto, mas mantém o caminho até o nó', () => {
    const result = applyFilters(index, { ...NO_FILTERS, categories: new Set(['file']) }, null);
    expect([...result.matching].every((id) => id.startsWith('file:'))).toBe(true);
    expect(result.visible.has(nodeIds.module('src/Loja'))).toBe(true);
    expect(result.visible.has(PROJECT_NODE_ID)).toBe(true);
    expect(result.matching.has(PROJECT_NODE_ID)).toBe(false);
  });

  it('só desatualizados fica com os que mudaram', () => {
    const result = applyFilters(index, { ...NO_FILTERS, onlyOutdated: true }, null);
    expect(result.matching.has(FECHAMENTO)).toBe(true);
    expect(result.matching.has(TABELA)).toBe(false);
  });

  it('só com lacuna fica com os que têm algo que o Spock não sabe', () => {
    const result = applyFilters(index, { ...NO_FILTERS, onlyGaps: true }, null);
    expect(result.matching.has(nodeIds.module('legado'))).toBe(true);
    expect(result.matching.has(TABELA)).toBe(false);
  });

  it('módulo mostra ele, os arquivos dele e só', () => {
    const result = applyFilters(index, { ...NO_FILTERS, module: 'src/Loja' }, null);
    expect(result.matching.has(FECHAMENTO)).toBe(true);
    expect(result.matching.has(nodeIds.module('tests'))).toBe(false);
  });

  it('profundidade conta saltos de relação a partir do selecionado', () => {
    const near = applyFilters(index, { ...NO_FILTERS, maxDepth: 1 }, TABELA);
    expect([...near.matching].sort()).toEqual([FECHAMENTO, TABELA].sort());
    const far = applyFilters(index, { ...NO_FILTERS, maxDepth: 2 }, TABELA);
    expect(far.matching.has(nodeIds.module('tests'))).toBe(true);
  });

  it('profundidade sem seleção não filtra nada', () => {
    const result = applyFilters(index, { ...NO_FILTERS, maxDepth: 1 }, null);
    expect(result.matching.size).toBe(result.total);
  });

  it('o que a busca achou vale como mais um filtro e se soma aos outros', () => {
    const hits = new Set([FECHAMENTO, TABELA]);
    expect(applyFilters(index, NO_FILTERS, null, hits).matching).toEqual(hits);
    const both = applyFilters(index, { ...NO_FILTERS, onlyOutdated: true }, null, hits);
    expect([...both.matching]).toEqual([FECHAMENTO]);
    expect(both.visible.has(nodeIds.module('src/Loja'))).toBe(true);
  });

  it('filtrar nunca altera o grafo', () => {
    const before = JSON.stringify(index.graph);
    applyFilters(index, { ...NO_FILTERS, onlyOutdated: true, categories: new Set(['file']) }, FECHAMENTO);
    expect(JSON.stringify(index.graph)).toBe(before);
  });
});

describe('impacto', () => {
  const node = (id: string, category: BrainNode['category']): BrainNode => ({
    id,
    category,
    label: id,
    detail: null,
    parentId: null,
    degree: 0,
    evidence: null,
    indexedAt: null,
    outdated: false,
    gaps: [],
    file: null,
    module: null,
    harness: null,
    text: null,
    origin: null
  });
  const uses = (source: string, target: string): BrainEdge => ({
    id: `${source}>${target}:uses`,
    source,
    target,
    kind: 'uses',
    proof: 'detected',
    count: 1
  });
  const chain = (nodes: BrainNode[], edges: BrainEdge[]): BrainGraph => ({
    nodes,
    edges,
    linksCut: 0,
    harnessGaps: [],
    filesListedAll: true
  });

  it('dependentes diretos e de segundo grau, sem repetir nem voltar ao próprio nó', () => {
    const graph = chain(
      [node('a', 'file'), node('b', 'file'), node('c', 'file')],
      [uses('b', 'a'), uses('c', 'b'), uses('a', 'c')]
    );
    const impact = impactOf(indexGraph(graph), 'a');
    expect(impact.direct.map((item) => item.id)).toEqual(['b']);
    expect(impact.second.map((item) => item.id)).toEqual(['c']);
  });

  it('um módulo dependente não abre o segundo grau de um arquivo: o mapa não diz qual arquivo dele usa', () => {
    const graph = chain(
      [node('f', 'file'), node('m', 'module'), node('n', 'module')],
      [uses('m', 'f'), uses('n', 'm')]
    );
    const impact = impactOf(indexGraph(graph), 'f');
    expect(impact.direct.map((item) => item.id)).toEqual(['m']);
    expect(impact.second).toEqual([]);
  });

  it('com os dados reais, o teste é dependente direto do arquivo e do módulo', () => {
    const index = indexGraph(brain());
    expect(impactOf(index, FECHAMENTO).direct.map((item) => item.id)).toEqual([nodeIds.module('tests')]);
    expect(impactOf(index, nodeIds.module('src/Loja')).direct.map((item) => item.id)).toEqual([
      nodeIds.module('tests')
    ]);
  });

  it('nó que ninguém usa não tem impacto', () => {
    expect(impactOf(indexGraph(brain()), nodeIds.module('tests'))).toEqual({ direct: [], second: [] });
  });
});

describe('indicadores', () => {
  const graph = brain();
  const indicators = brainIndicators({ knowledge, map, registry, graph });

  it('cobertura e frescor são as contagens do motor, não uma razão inventada', () => {
    expect(indicators.coverage).toEqual({ indexed: knowledge.indexed, allowed: knowledge.allowed });
    expect(indicators.freshness).toEqual({ outdated: knowledge.outdated, pending: knowledge.pending });
  });

  it('sem índice lido, cobertura e frescor ficam sem dado', () => {
    const none = brainIndicators({
      knowledge: { ...knowledge, indexState: 'runtimeStopped' },
      map: { ...map, state: 'unavailable' },
      registry: [],
      graph
    });
    expect(none.coverage).toBeNull();
    expect(none.freshness).toBeNull();
    expect(none.relations).toBeNull();
    expect(none.analysis.historyReadAt).toBeNull();
  });

  it('relações mapeadas é imports + uses + tests', () => {
    expect(indicators.relations).toEqual({ ...map.relations, total: 3 });
  });

  it('os domínios são só as categorias que têm nó', () => {
    expect(indicators.domains).toEqual(['project', 'module', 'file', 'knowledge', 'shared', 'decision', 'external']);
    expect(
      brainIndicators({ knowledge, map, registry, graph: brain({ shared: [], decisions: [] }) }).domains
    ).not.toContain('shared');
  });

  it('cada lacuna traz contagem e motivo', () => {
    const codes = indicators.gaps.map((gap) => gap.code);
    expect(codes).toContain('unmapped:go');
    expect(codes).toContain('candidates');
    expect(codes).toContain('broken-anchors');
    expect(codes).toContain('unauthorized-sources');
    expect(indicators.gaps.every((gap) => gap.count > 0 && gap.text.length > 0)).toBe(true);
  });

  const calm = {
    ...graph,
    nodes: graph.nodes.map((node) => ({ ...node, outdated: false, evidence: null }))
  };

  it('o resumo diz o que está na cena, com relações só quando o mapa as trouxe', () => {
    expect(brainSummary(calm, 3)).toBe('Mapa do projeto: 4 módulos, 6 arquivos, 3 relações');
    expect(brainSummary(calm, null)).toBe('Mapa do projeto: 4 módulos, 6 arquivos');
  });

  it('o resumo conta também o que o desenho só mostra por cor e marca: violações e itens desatualizados', () => {
    const [first, second, third] = calm.nodes;
    const alarmed = {
      ...calm,
      nodes: calm.nodes.map((node) =>
        node.id === first!.id
          ? { ...node, evidence: { commits: 0, violations: 2, anchored: 0, pullRequests: 0 } }
          : node.id === second!.id || node.id === third!.id
            ? { ...node, outdated: true }
            : node
      )
    };

    expect(brainSummary(alarmed, 3)).toBe(
      'Mapa do projeto: 4 módulos, 6 arquivos, 3 relações. 1 item com violação, 2 itens desatualizados'
    );
    expect(alertCounts(alarmed)).toEqual({ violations: 1, outdated: 2 });
    expect(alertCounts(calm)).toEqual({ violations: 0, outdated: 0 });
  });
});
