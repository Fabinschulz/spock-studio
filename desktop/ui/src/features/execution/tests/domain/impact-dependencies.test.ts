import { describe, expect, it } from 'vitest';

import { knowledgeGraphSchema, workflowResultSchema } from '@/shared/schema';

import {
  buildFileDependencies,
  impactFilePaths,
  moduleOf,
  recordedDependencies
} from '../../domain/impact-dependencies';
import type { EvidenceView } from '../../domain/run-workspace';

const evidence = (filePath: string, citedByImpact: boolean): EvidenceView => ({
  chunkId: `c-${filePath}`,
  filePath,
  excerpt: null,
  score: null,
  hash: null,
  freshness: 'unknown',
  citedByImpact
});

const file = (path: string, extra: Partial<{ unmapped: boolean }> = {}) => ({
  path,
  language: 'csharp',
  indexedAt: null,
  degree: 1,
  test: false,
  unmapped: false,
  commits: 0,
  violations: 0,
  anchored: 0,
  pullRequests: 0,
  ...extra
});

const detail = knowledgeGraphSchema.parse({
  projectId: 'p-aaaaaaaaaaaa',
  state: 'read',
  overview: null,
  module: {
    module: 'src/Loja',
    members: 4,
    truncated: true,
    files: [file('src/Loja/Pedido.cs'), file('src/Loja/Legado.pl', { unmapped: true })],
    links: [
      { source: 'src/Loja/Fechamento.cs', target: 'src/Loja/Pedido.cs', kind: 'imports' },
      { source: 'src/Loja/Pedido.cs', target: 'src/Loja/Preco.cs', kind: 'uses' },
      { source: 'src/Loja/PedidoTests.cs', target: 'src/Loja/Pedido.cs', kind: 'tests' },
      { source: 'src/Loja/Pedido.cs', target: 'src/Loja/Outro.cs', kind: 'mentions' }
    ],
    external: [
      { file: 'src/Loja/Pedido.cs', module: 'src/Frete', kind: 'imports', direction: 'out', count: 2 },
      { file: 'src/Loja/Pedido.cs', module: 'src/Relatorio', kind: 'uses', direction: 'in', count: 1 },
      { file: 'src/Loja/Preco.cs', module: 'src/Frete', kind: 'imports', direction: 'out', count: 1 }
    ]
  }
}).module!;

describe('impactFilePaths', () => {
  it('traz só os arquivos citados pelo impacto, sem repetir e sem referências', () => {
    const paths = impactFilePaths([
      evidence('src/A.cs', true),
      evidence('src/A.cs', true),
      evidence('src/B.cs', false),
      evidence('@reference/guia.md', true)
    ]);

    expect(paths).toEqual(['src/A.cs']);
  });
});

describe('moduleOf', () => {
  it('escolhe o módulo mais específico e usa a raiz para arquivo sem pasta', () => {
    const modules = ['.', 'src', 'src/Loja'];

    expect(moduleOf('src/Loja/Pedido.cs', modules)).toBe('src/Loja');
    expect(moduleOf('src/Outro/X.cs', modules)).toBe('src');
    expect(moduleOf('Makefile', modules)).toBe('.');
    expect(moduleOf('docs/a.md', ['src'])).toBeNull();
    expect(moduleOf('Makefile', ['src'])).toBeNull();
  });
});

describe('buildFileDependencies', () => {
  const details = new Map([['src/Loja', detail]]);
  const modules = ['src/Loja', 'src/Frete'];

  it('separa quem depende do arquivo e do que ele depende, dentro e fora do módulo', () => {
    const [pedido] = buildFileDependencies(['src/Loja/Pedido.cs'], modules, details);

    expect(pedido?.status).toBe('read');
    expect(pedido?.dependents).toEqual([
      { label: 'src/Loja/Fechamento.cs', scope: 'file', relation: 'imports' },
      { label: 'src/Loja/PedidoTests.cs', scope: 'file', relation: 'tests' },
      { label: 'src/Relatorio', scope: 'module', relation: 'uses' }
    ]);
    expect(pedido?.dependencies).toEqual([
      { label: 'src/Loja/Preco.cs', scope: 'file', relation: 'uses' },
      { label: 'src/Frete', scope: 'module', relation: 'imports' }
    ]);
  });

  it('diz o que não sabe em vez de afirmar que não há dependências', () => {
    const result = buildFileDependencies(
      ['src/Loja/Escondido.cs', 'src/Loja/Legado.pl', 'docs/guia.md'],
      modules,
      details
    );

    expect(result.map((item) => item.status)).toEqual(['outsideCut', 'unmapped', 'noModule']);
    expect(result.every((item) => item.dependents.length === 0 && item.dependencies.length === 0)).toBe(true);
  });
});

describe('recordedDependencies', () => {
  const neighbor = (file: string, kind: 'imports' | 'uses' | 'tests') => ({ file, kind });
  const parse = (files: unknown[], extra: Record<string, unknown> = {}) =>
    workflowResultSchema.parse({
      kind: 'workflow',
      dependencyGraph: {
        schema: 'engineering.impact.graph.v1',
        source: 'index',
        indexComplete: true,
        readAt: '2026-11-02T19:00:00.000+00:00',
        files,
        ...extra
      }
    }).dependencyGraph;
  const file = (path: string, state: string, dependents = {}, dependencies = {}) => ({
    file: path,
    state,
    indexedAt: state === 'notIndexed' || state === 'notRead' ? null : '2026-11-02T18:59:00.000+00:00',
    dependents: { total: 0, cut: false, items: [], ...dependents },
    dependencies: { total: 0, items: [], ...dependencies }
  });

  it('sem o campo, a execução é de antes da gravação e não há o que mostrar', () => {
    expect(recordedDependencies(undefined)).toBeNull();
    expect(recordedDependencies(parse([]))).toBeNull();
  });

  it('traz o gravado como veio: os dois lados, o estado de cada arquivo e o índice incompleto', () => {
    const recorded = recordedDependencies(
      parse(
        [
          file(
            'src/A.cs',
            'read',
            { total: 2, items: [neighbor('tests/ATests.cs', 'tests'), neighbor('src/B.cs', 'uses')] },
            { total: 1, items: [neighbor('src/C.cs', 'imports')] }
          ),
          file('legado/x.go', 'unmapped'),
          file('docs/a.md', 'noExtractor')
        ],
        { indexComplete: false }
      )
    );

    expect(recorded?.indexComplete).toBe(false);
    expect(recorded?.files.map((item) => item.state)).toEqual(['read', 'unmapped', 'noExtractor']);
    expect(recorded?.files[0]?.dependents.neighbors).toEqual([
      { label: 'tests/ATests.cs', scope: 'file', relation: 'tests' },
      { label: 'src/B.cs', scope: 'file', relation: 'uses' }
    ]);
    expect(recorded?.files[0]?.dependencies.neighbors).toEqual([
      { label: 'src/C.cs', scope: 'file', relation: 'imports' }
    ]);
  });

  it('mantém o total verdadeiro quando só os primeiros foram gravados e marca o corte do índice', () => {
    const recorded = recordedDependencies(
      parse([file('src/A.cs', 'read', { total: 200, cut: true, items: [neighbor('src/B.cs', 'uses')] })])
    );

    expect(recorded?.files[0]?.dependents).toMatchObject({ total: 200, atLeast: true });
    expect(recorded?.files[0]?.dependents.neighbors).toHaveLength(1);
  });

  it('lê o grafo v2 com o transitivo: a lista segue a mesma, com o corte, e o v1 guardado continua legível', () => {
    const node = (path: string, distance: number, via: string, strength = 'strong') => ({
      file: path,
      kind: 'uses',
      distance,
      strength,
      pathConfidence: strength === 'strong' ? 'extracted' : 'inferred',
      via
    });
    const graph = workflowResultSchema.parse({
      kind: 'workflow',
      dependencyGraph: {
        schema: 'engineering.impact.graph.v2',
        source: 'index',
        indexComplete: true,
        readAt: '2026-11-02T19:00:00.000+00:00',
        depth: 2,
        graphRevision: 7,
        files: [
          file('src/A.cs', 'read', {
            total: 5,
            cut: true,
            items: [node('src/B.cs', 1, 'src/A.cs'), node('src/C.cs', 2, 'src/B.cs', 'probable')]
          })
        ],
        cut: { byDepth: [{ depth: 2, omitted: 3 }], byTotal: 0, omitted: 3 },
        blindSpots: [{ kind: 'approximation', detail: 'O mapa é uma aproximação.', where: null }],
        stale: { checked: false, files: [] }
      }
    }).dependencyGraph;

    expect(graph?.schema).toBe('engineering.impact.graph.v2');
    const recorded = recordedDependencies(graph);
    expect(recorded?.files[0]?.dependents.neighbors).toEqual([
      { label: 'src/B.cs', scope: 'file', relation: 'uses' },
      { label: 'src/C.cs', scope: 'file', relation: 'uses' }
    ]);
    expect(recorded?.files[0]?.dependents).toMatchObject({ total: 5, atLeast: true });
    expect(parse([file('src/A.cs', 'read')])?.schema).toBe('engineering.impact.graph.v1');
  });

  it('lista vazia de arquivo lido fica vazia, sem virar "sem dependências"', () => {
    const [only] = recordedDependencies(parse([file('src/A.cs', 'read')]))!.files;

    expect(only).toMatchObject({
      state: 'read',
      dependents: { total: 0, neighbors: [] },
      dependencies: { total: 0, neighbors: [] }
    });
  });
});
