import { describe, expect, it } from 'vitest';

import { moduleOfPath } from '../../../domain/brain/brain-adapter';
import { nodeIds, PROJECT_NODE_ID } from '../../../domain/brain/brain-model';
import { brain, lojaModule, overview, registry } from '../../support/brain-test-data';

const FECHAMENTO = 'src/Loja/Pedidos/Fechamento.cs';

describe('moduleOfPath', () => {
  const ids = ['src/Loja', 'src', 'tests', '.'];

  it('escolhe o maior módulo que contém o caminho', () => {
    expect(moduleOfPath('src/Loja/Pedidos/Fechamento.cs', ids)).toBe('src/Loja');
    expect(moduleOfPath('src/Outro/x.cs', ids)).toBe('src');
  });

  it('arquivo solto na raiz é do módulo da raiz, e só se ele existe', () => {
    expect(moduleOfPath('README.md', ids)).toBe('.');
    expect(moduleOfPath('README.md', ['src'])).toBeNull();
  });

  it('caminho que nenhum módulo conhecido contém não vira palpite', () => {
    expect(moduleOfPath('docs/guia.md', ['src', 'tests'])).toBeNull();
  });

  it('aceita barra invertida e prefixo ./ do jeito que algumas âncoras chegam', () => {
    expect(moduleOfPath('./src/Loja/x.cs', ids)).toBe('src/Loja');
    expect(moduleOfPath('src\\Loja\\x.cs', ids)).toBe('src/Loja');
  });
});

describe('buildBrainGraph', () => {
  it('traz o projeto, os módulos do mapa e os arquivos só do módulo aberto', () => {
    const graph = brain();
    const byCategory = (category: string) => graph.nodes.filter((node) => node.category === category);
    expect(byCategory('project')).toHaveLength(1);
    expect(byCategory('module').map((node) => node.id)).toEqual(
      overview.modules.map((module) => nodeIds.module(module.id))
    );
    expect(byCategory('file').map((node) => node.detail)).toEqual(lojaModule.files.map((file) => file.path));
  });

  it('sem módulo aberto, nenhum arquivo entra e o módulo diz que não foi aberto', () => {
    const graph = brain({ modules: new Map() });
    expect(graph.nodes.filter((node) => node.category === 'file')).toHaveLength(0);
    expect(graph.nodes.find((node) => node.id === nodeIds.module('src/Loja'))?.module).toMatchObject({
      loaded: false,
      shown: 0,
      members: 2
    });
  });

  it('liga os módulos pelas relações que o índice detectou, com a contagem real', () => {
    const edge = brain().edges.find((item) => item.kind === 'tests' && item.source === nodeIds.module('tests'));
    expect(edge).toMatchObject({ target: nodeIds.module('src/Loja'), proof: 'detected', count: 1 });
  });

  it('liga arquivo a arquivo e, para fora do módulo, arquivo a módulo na direção certa', () => {
    const { edges } = brain();
    expect(edges).toContainEqual(
      expect.objectContaining({
        source: nodeIds.file(FECHAMENTO),
        target: nodeIds.file('src/Loja/Frete/Tabela.cs'),
        kind: 'uses',
        proof: 'detected'
      })
    );
    // O teste (módulo `tests`) depende do arquivo: a aresta sai do módulo e chega ao arquivo.
    expect(edges).toContainEqual(
      expect.objectContaining({ source: nodeIds.module('tests'), target: nodeIds.file(FECHAMENTO), kind: 'tests' })
    );
  });

  it('um módulo é filho do projeto e um arquivo é filho do módulo', () => {
    const { nodes } = brain();
    expect(nodes.find((node) => node.id === nodeIds.module('src/Loja'))?.parentId).toBe(PROJECT_NODE_ID);
    expect(nodes.find((node) => node.id === nodeIds.file(FECHAMENTO))?.parentId).toBe(nodeIds.module('src/Loja'));
  });

  it('marca o arquivo desatualizado pelo estado do índice, e só ele', () => {
    const { nodes } = brain();
    expect(nodes.find((node) => node.id === nodeIds.file(FECHAMENTO))?.outdated).toBe(true);
    expect(nodes.find((node) => node.id === nodeIds.file('src/Loja/Frete/Tabela.cs'))?.outdated).toBe(false);
    expect(nodes.find((node) => node.id === nodeIds.module('src/Loja'))?.outdated).toBe(true);
    expect(nodes.find((node) => node.id === nodeIds.module('tests'))?.outdated).toBe(false);
  });

  it('diz a lacuna do módulo cuja linguagem não tem extrator', () => {
    const legado = brain().nodes.find((node) => node.id === nodeIds.module('legado'));
    expect(legado?.gaps.join(' ')).toContain('sem extrator');
  });

  it('só o conhecimento válido vira nó: candidato espera e o resto não vale', () => {
    const { nodes } = brain();
    const knowledgeNodes = nodes.filter((node) => node.category === 'knowledge');
    const valid = registry.filter((entry) => entry.state === 'valid');
    expect(knowledgeNodes.map((node) => node.id).sort()).toEqual(
      valid.map((entry) => nodeIds.knowledge(entry.id)).sort()
    );
    expect(registry.some((entry) => entry.state === 'candidate')).toBe(true);
  });

  it('âncora que o índice não conhece fica como lacuna e a aresta quebrada não finge estar viva', () => {
    const entry = registry.find((item) => item.state === 'valid')!;
    const graph = brain();
    const node = graph.nodes.find((item) => item.id === nodeIds.knowledge(entry.id))!;
    // `src/Gone.cs` está fora dos módulos do mapa: nenhuma aresta, e a lacuna diz por quê.
    expect(graph.edges.filter((edge) => edge.source === node.id && edge.kind === 'anchors')).toHaveLength(0);
    expect(node.gaps.join(' ')).toContain('para fora dos módulos');
    expect(node.outdated).toBe(entry.freshness !== 'fresh');
  });

  it('âncora em arquivo aberto liga ao arquivo; em módulo fechado, ao módulo, e a prova segue o frescor', () => {
    const entry = registry.find((item) => item.state === 'valid')!;
    const anchored = (path: string, freshness: string) =>
      brain({
        registry: [
          { ...entry, anchors: [{ path, hash: null }], freshness },
          ...registry.filter((item) => item.id !== entry.id)
        ]
      }).edges.find((edge) => edge.kind === 'anchors');

    expect(anchored(FECHAMENTO, 'fresh')).toMatchObject({ target: nodeIds.file(FECHAMENTO), proof: 'declared' });
    expect(anchored('web/src/App.tsx', 'stale')).toMatchObject({ target: nodeIds.module('web/src'), proof: 'broken' });
  });

  it('a decisão fica ligada ao projeto e a nenhum código', () => {
    const { nodes, edges } = brain();
    const decision = nodes.find((node) => node.category === 'decision')!;
    expect(edges.filter((edge) => edge.source === decision.id || edge.target === decision.id)).toEqual([
      expect.objectContaining({ source: PROJECT_NODE_ID, kind: 'contains' })
    ]);
  });

  it('fonte externa não autorizada diz que os itens dela não entram', () => {
    const external = brain().nodes.filter((node) => node.category === 'external');
    expect(external).toHaveLength(2);
    expect(external.some((node) => node.gaps.join(' ').includes('Não autorizada'))).toBe(true);
  });

  it('é puro: a mesma entrada dá o mesmo grafo', () => {
    expect(brain()).toEqual(brain());
  });
});
