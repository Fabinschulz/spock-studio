import { describe, expect, it } from 'vitest';

import { buildBrainGraph } from '../../../domain/brain/brain-adapter';
import { brainIndicators } from '../../../domain/brain/brain-indicators';
import { nodeIds } from '../../../domain/brain/brain-model';
import { ambiguityText, confidenceLabel } from '../../../domain/brain/brain-text';
import { brain, knowledge, lojaModule, map, overview, registry, sources } from '../../support/brain-test-data';

const FECHAMENTO = 'src/Loja/Pedidos/Fechamento.cs';
const TABELA = 'src/Loja/Frete/Tabela.cs';
const PARTES = ['src/Loja/Frete/Tabela.cs', 'src/Loja/Frete/Tabela.Cache.cs', 'src/Loja/Frete/Tabela.Regras.cs'];

const withLinks = (links: typeof lojaModule.links) =>
  brain({ modules: new Map([['src/Loja', { ...lojaModule, links }]]) });

describe('confiança da relação no mapa', () => {
  it('a relação entre arquivos traz a classe que o índice gravou, em palavras', () => {
    const edge = brain().edges.find(
      (item) => item.source === nodeIds.file(FECHAMENTO) && item.target === nodeIds.file(TABELA)
    );
    expect(edge?.confidence).toBe('inferred');
    expect(confidenceLabel('inferred')).toBe('inferida');
    expect(confidenceLabel('extracted')).toBe('extraída do texto');
    expect(confidenceLabel('declared')).toBe('declarada');
  });

  it('uma classe que a tela não conhece aparece como veio do motor', () => {
    expect(confidenceLabel('resolved')).toBe('resolved');
  });

  it('a relação ambígua leva os candidatos e quantos são de verdade', () => {
    const graph = withLinks([
      {
        source: FECHAMENTO,
        target: TABELA,
        kind: 'uses',
        confidence: 'ambiguous',
        candidates: PARTES,
        candidatesTotal: 5
      }
    ]);

    const edge = graph.edges.find((item) => item.confidence === 'ambiguous');

    expect(edge).toMatchObject({ kind: 'uses', candidates: PARTES, candidatesTotal: 5 });
    expect(ambiguityText(edge!)).toBe('Pode ser Tabela.cs, Tabela.Cache.cs, Tabela.Regras.cs e mais 2.');
  });

  it('a ambiguidade sem lista diz só que há mais de um destino', () => {
    expect(ambiguityText({ confidence: 'ambiguous' })).toBe('Mais de um arquivo pode ser o destino.');
  });

  it('a relação firme não diz nada de ambiguidade', () => {
    expect(ambiguityText({ confidence: 'inferred' })).toBeNull();
    expect(ambiguityText({})).toBeNull();
  });

  it('entre módulos, a aresta soma quantos pares são ambíguos, e some quando não há', () => {
    const graph = brain({
      overview: {
        ...overview,
        links: overview.links.map((link) => ({ ...link, ambiguous: link.kind === 'tests' ? 1 : 0 }))
      }
    });

    const edge = graph.edges.find((item) => item.kind === 'tests' && item.source === nodeIds.module('tests'))!;

    expect(edge.ambiguous).toBe(1);
    expect(ambiguityText(edge)).toBe('1 par tem mais de um destino possível.');
    expect(ambiguityText({ ambiguous: 3 })).toBe('3 pares têm mais de um destino possível.');
    expect(brain().edges.every((item) => item.ambiguous === undefined)).toBe(true);
  });

  it('um motor que ainda não manda os campos novos não muda o grafo', () => {
    const old = withLinks(lojaModule.links.map(({ source, target, kind }) => ({ source, target, kind })));

    expect(old.edges.every((item) => item.confidence === undefined)).toBe(true);
    expect(old.nodes.every((node) => !node.gaps.join(' ').includes('cortada'))).toBe(true);
  });
});

describe('arestas cortadas pelo teto do extrator', () => {
  const cutModule = {
    ...lojaModule,
    files: lojaModule.files.map((file) => (file.path === FECHAMENTO ? { ...file, edgesDropped: 37 } : file))
  };
  const cutOverview = {
    ...overview,
    modules: overview.modules.map((module) => (module.id === 'src/Loja' ? { ...module, edgesCut: 1 } : module))
  };

  it('o arquivo cortado diz quantas arestas ficaram fora, em texto', () => {
    const graph = buildBrainGraph(sources({ overview: cutOverview, modules: new Map([['src/Loja', cutModule]]) }));

    const file = graph.nodes.find((node) => node.id === nodeIds.file(FECHAMENTO))!;
    const other = graph.nodes.find((node) => node.id === nodeIds.file(TABELA))!;

    expect(file.gaps.join(' ')).toContain('37 arestas cortadas');
    expect(other.gaps).toEqual([]);
  });

  it('uma aresta cortada usa o singular', () => {
    const one = {
      ...cutModule,
      files: cutModule.files.map((file) => ({ ...file, edgesDropped: file.path === FECHAMENTO ? 1 : 0 }))
    };

    const graph = buildBrainGraph(sources({ modules: new Map([['src/Loja', one]]) }));

    expect(graph.nodes.find((node) => node.id === nodeIds.file(FECHAMENTO))!.gaps.join(' ')).toContain(
      '1 aresta cortada'
    );
  });

  it('o módulo diz quantos arquivos passaram do teto', () => {
    const graph = buildBrainGraph(sources({ overview: cutOverview }));

    const module = graph.nodes.find((node) => node.id === nodeIds.module('src/Loja'))!;

    expect(module.gaps.join(' ')).toContain('1 arquivo tem arestas cortadas');
    expect(graph.nodes.find((node) => node.id === nodeIds.module('tests'))!.gaps.join(' ')).not.toContain('cortadas');
  });

  it('o arquivo cortado e o sem extrator somam as duas lacunas', () => {
    const both = {
      ...cutModule,
      files: cutModule.files.map((file) => ({
        ...file,
        unmapped: file.path === FECHAMENTO,
        edgesDropped: file.path === FECHAMENTO ? 4 : 0
      }))
    };

    const gaps = buildBrainGraph(sources({ modules: new Map([['src/Loja', both]]) })).nodes.find(
      (node) => node.id === nodeIds.file(FECHAMENTO)
    )!.gaps;

    expect(gaps).toHaveLength(2);
  });
});

describe('indicadores de confiança e corte', () => {
  const graph = brain();

  it('contam as arestas cortadas e as relações ambíguas do mapa, cada uma com o motivo', () => {
    const gaps = brainIndicators({
      knowledge,
      map: { ...map, edgesCut: 2, edgesDropped: 91, ambiguous: 1243 },
      registry,
      graph
    }).gaps;

    expect(gaps.find((gap) => gap.code === 'edges-cut')).toMatchObject({ count: 2 });
    expect(gaps.find((gap) => gap.code === 'edges-cut')?.text).toContain('91 arestas ficaram fora do mapa');
    expect(gaps.find((gap) => gap.code === 'ambiguous-edges')).toMatchObject({ count: 1243 });
  });

  it('sem corte nem ambiguidade, ou de um motor que não manda, nenhuma lacuna nova aparece', () => {
    const codes = (value: typeof map) =>
      brainIndicators({ knowledge, map: value, registry, graph }).gaps.map((gap) => gap.code);

    expect(codes({ ...map, edgesCut: 0, edgesDropped: 0, ambiguous: 0 })).not.toContain('edges-cut');
    expect(codes(map)).not.toContain('ambiguous-edges');
  });

  it('sem o índice lido, não afirma nada', () => {
    const gaps = brainIndicators({
      knowledge,
      map: { ...map, state: 'unavailable', ambiguous: 5 },
      registry,
      graph
    }).gaps;

    expect(gaps.map((gap) => gap.code)).not.toContain('ambiguous-edges');
  });
});
