import { describe, expect, it } from 'vitest';

import {
  applyFilters,
  applyViewMode,
  currentViewMode,
  isFiltering,
  NO_FILTERS,
  VIEW_MODES
} from '../../../domain/brain/brain-filters';
import { indexGraph } from '../../../domain/brain/brain-graph';
import { nodeIds, type BrainCategory } from '../../../domain/brain/brain-model';
import { categoryCounts, moduleToOpen, toggleCategory } from '../../../domain/brain/brain-scene';
import { brainRows } from '../../../domain/brain/brain-table';
import { brain } from '../../support/brain-test-data';

const index = indexGraph(brain());
const FECHAMENTO = nodeIds.file('src/Loja/Pedidos/Fechamento.cs');

describe('modos de ver o mapa', () => {
  it('cada modo é só uma combinação de filtros: a rede completa não filtra nada', () => {
    expect(isFiltering(applyViewMode(NO_FILTERS, 'full'))).toBe(false);
    expect(isFiltering(applyViewMode(NO_FILTERS, 'modules'))).toBe(true);
  });

  it('reconhece o modo que os filtros formam, e nenhum quando a combinação é à mão', () => {
    for (const { id } of VIEW_MODES) expect(currentViewMode(applyViewMode(NO_FILTERS, id))).toBe(id);
    expect(currentViewMode({ ...NO_FILTERS, categories: new Set(['decision', 'file']) })).toBeNull();
  });

  it('trocar de modo mantém módulo, estado e profundidade', () => {
    const filters = { ...NO_FILTERS, module: 'src/Loja', onlyOutdated: true, maxDepth: 2 };
    expect(applyViewMode(filters, 'files')).toMatchObject({ module: 'src/Loja', onlyOutdated: true, maxDepth: 2 });
  });

  it('"Módulos" deixa passar só módulos; "Arquivos" só arquivos', () => {
    const modules = applyFilters(index, applyViewMode(NO_FILTERS, 'modules'), null);
    expect([...modules.matching].every((id) => index.byId.get(id)?.category === 'module')).toBe(true);
    const files = applyFilters(index, applyViewMode(NO_FILTERS, 'files'), null);
    expect([...files.matching].every((id) => index.byId.get(id)?.category === 'file')).toBe(true);
    expect(files.matching.size).toBeGreaterThan(0);
  });
});

describe('categorias na legenda', () => {
  const available = ['module', 'file', 'decision'] as const;

  it('esconder a primeira vira "todas menos esta", e mostrar de volta devolve o conjunto vazio', () => {
    const hidden = toggleCategory(new Set(), 'file', available);
    expect([...hidden].sort()).toEqual(['decision', 'module']);
    expect(toggleCategory(hidden, 'file', available).size).toBe(0);
  });

  it('não deixa a cena sem nenhuma categoria', () => {
    const one = new Set<BrainCategory>(['module']);
    expect(toggleCategory(one, 'module', available)).toEqual(one);
  });

  it('conta os nós de cada categoria no grafo inteiro', () => {
    const counts = categoryCounts(index.graph);
    expect(counts.get('module')).toBeGreaterThan(0);
    expect([...counts.values()].reduce((a, b) => a + b, 0)).toBe(index.graph.nodes.length);
  });
});

describe('linhas da tabela', () => {
  const everything = new Set(index.graph.nodes.map((node) => node.id));
  const rows = brainRows(index, everything);

  it('traz um item por nó, sem o projeto', () => {
    expect(rows).toHaveLength(index.graph.nodes.length - 1);
    expect(rows.some((row) => row.category === 'project')).toBe(false);
  });

  it('diz módulo, estado, relações e leitura do índice do arquivo', () => {
    const row = rows.find((candidate) => candidate.id === FECHAMENTO);
    expect(row).toMatchObject({ name: 'Fechamento.cs', module: 'src/Loja', status: 'outdated', indexing: 'outdated' });
    expect(row?.relations).toBeGreaterThan(0);
  });

  it('só devolve o que passa na busca e nos filtros', () => {
    expect(brainRows(index, new Set([FECHAMENTO])).map((row) => row.id)).toEqual([FECHAMENTO]);
  });
});

describe('duplo clique no desenho', () => {
  const modules = index.graph.nodes.filter((node) => node.category === 'module');

  it('abre o módulo que ainda está fechado e tem arquivos no índice', () => {
    const closed = modules.find((node) => node.module && !node.module.loaded && node.module.members > 0);
    expect(closed).toBeDefined();
    expect(moduleToOpen(index, closed!.id)).toBe(closed!.id.slice('module:'.length));
  });

  it('não faz nada num módulo já aberto, num módulo vazio nem num item que não é módulo', () => {
    const open = modules.find((node) => node.module?.loaded);
    expect(open).toBeDefined();
    expect(moduleToOpen(index, open!.id)).toBeNull();
    expect(moduleToOpen(index, FECHAMENTO)).toBeNull();
    expect(moduleToOpen(index, 'module:nao-existe')).toBeNull();
    for (const node of modules.filter((item) => item.module?.members === 0)) {
      expect(moduleToOpen(index, node.id)).toBeNull();
    }
  });
});
