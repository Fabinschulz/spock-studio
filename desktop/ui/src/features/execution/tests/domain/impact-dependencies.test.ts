import { describe, expect, it } from 'vitest';

import { knowledgeGraphSchema } from '@/shared/schema';

import { buildFileDependencies, impactFilePaths, moduleOf } from '../../domain/impact-dependencies';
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
