import engineeringSeries from '@contracts/fixtures/engineering/knowledge-series.json';
import { describe, expect, it } from 'vitest';

import { knowledgeSeriesSchema, type KnowledgeSeries } from '@/shared/schema';

import { activityScope, periodText } from '../../../domain/brain/brain-activity';
import { applyFilters, NO_FILTERS } from '../../../domain/brain/brain-filters';
import { indexGraph } from '../../../domain/brain/brain-graph';
import { nodeIds } from '../../../domain/brain/brain-model';
import { WHOLE_PERIOD } from '../../../domain/brain/brain-series';
import { brain } from '../../support/brain-test-data';

const series: KnowledgeSeries = knowledgeSeriesSchema.parse(engineeringSeries);
const index = indexGraph(brain());
// jan: legado, src/Loja, web/src, tests · fev: ninguém · mar: legado, web/src.

const fadedModules = (faded: ReadonlySet<string>) => [...faded].filter((id) => id.startsWith('module:')).sort();

describe('o período do mapa', () => {
  it('esmaece o módulo sem commit no período e conta quantos passam de quantos', () => {
    const scope = activityScope(index, series, { from: '2026-03', to: '2026-03' });
    expect(fadedModules(scope!.faded)).toEqual([nodeIds.module('src/Loja'), nodeIds.module('tests')]);
    expect(scope).toMatchObject({ passing: 2, total: 4, unknown: 0 });
  });

  it('esmaece também os arquivos do módulo esmaecido, e só eles', () => {
    const scope = activityScope(index, series, { from: '2026-03', to: '2026-03' });
    expect(scope!.faded.has(nodeIds.file('src/Loja/Pedidos/Fechamento.cs'))).toBe(true);
    expect(scope!.faded.has(nodeIds.module('legado'))).toBe(false);
  });

  it('um mês sem commit esmaece todos os módulos', () => {
    const scope = activityScope(index, series, { from: '2026-02', to: '2026-02' });
    expect(scope).toMatchObject({ passing: 0, total: 4 });
  });

  it('o período todo deixa passar quem teve commit em qualquer mês', () => {
    const scope = activityScope(index, series, WHOLE_PERIOD);
    expect(scope).toMatchObject({ passing: 4, total: 4 });
    expect(scope!.faded.size).toBe(0);
  });

  it('o período aberto de um lado vale daquele mês em diante', () => {
    expect(activityScope(index, series, { from: '2026-02', to: null })).toMatchObject({ passing: 2 });
    expect(activityScope(index, series, { from: null, to: '2026-02' })).toMatchObject({ passing: 4 });
  });

  it('não esmaece nada sem série, sem índice ou sem commits com data', () => {
    expect(activityScope(index, null, WHOLE_PERIOD)).toBeNull();
    expect(activityScope(index, { ...series, state: 'notIndexed' }, WHOLE_PERIOD)).toBeNull();
    expect(activityScope(index, { ...series, state: 'unavailable' }, WHOLE_PERIOD)).toBeNull();
    expect(activityScope(index, { ...series, commits: 0, project: [], modules: [] }, WHOLE_PERIOD)).toBeNull();
  });

  it('com a série cortada, o módulo que ela não lista não é esmaecido e entra na conta de quem não se sabe', () => {
    const cut = { ...series, modulesCut: 3, modules: series.modules.filter((module) => module.id !== 'tests') };
    const scope = activityScope(index, cut, { from: '2026-02', to: '2026-02' });
    expect(fadedModules(scope!.faded)).not.toContain(nodeIds.module('tests'));
    expect(scope).toMatchObject({ unknown: 1, passing: 1, total: 4 });
  });

  it('nunca altera o grafo nem os filtros: o que passa nos filtros é o mesmo com e sem período', () => {
    const before = applyFilters(index, NO_FILTERS, null);
    const nodes = index.graph.nodes.length;
    const edges = index.graph.edges.length;
    activityScope(index, series, { from: '2026-02', to: '2026-02' });
    expect(index.graph.nodes).toHaveLength(nodes);
    expect(index.graph.edges).toHaveLength(edges);
    expect(applyFilters(index, NO_FILTERS, null)).toEqual(before);
  });
});

describe('o período dito por extenso', () => {
  it('diz os dois lados, um lado só, um mês só e o histórico inteiro', () => {
    expect(periodText({ from: '2026-01', to: '2026-03' })).toBe('de jan/2026 a mar/2026');
    expect(periodText({ from: '2026-03', to: '2026-03' })).toBe('em mar/2026');
    expect(periodText({ from: '2026-02', to: null })).toBe('desde fev/2026');
    expect(periodText({ from: null, to: '2026-02' })).toBe('até fev/2026');
    expect(periodText(WHOLE_PERIOD)).toBe('em todo o histórico do índice');
  });
});
