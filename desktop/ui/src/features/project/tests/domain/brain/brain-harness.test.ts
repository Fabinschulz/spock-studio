import engineeringCatalog from '@contracts/fixtures/engineering/catalog.json';
import engineeringHarness from '@contracts/fixtures/engineering/harness.json';
import engineeringRevisions from '@contracts/fixtures/engineering/revisions.json';
import { describe, expect, it } from 'vitest';

import { harnessCatalogSchema, harnessRevisionsSchema, harnessStatusSchema, type HarnessStatus } from '@/shared/schema';

import { buildBrainGraph, type HarnessSources, type MapModule } from '../../../domain/brain/brain-adapter';
import { applyFilters, applyViewMode, NO_FILTERS } from '../../../domain/brain/brain-filters';
import { indexGraph } from '../../../domain/brain/brain-graph';
import { impactOf } from '../../../domain/brain/brain-impact';
import { brainIndicators } from '../../../domain/brain/brain-indicators';
import { nodeIds, PROJECT_NODE_ID } from '../../../domain/brain/brain-model';
import { brokenLabel, proofLabel } from '../../../domain/brain/brain-text';
import { knowledge, lojaModule, map, overview, registry, sources } from '../../support/brain-test-data';

const golden = harnessStatusSchema.parse(engineeringHarness);
const catalog = harnessCatalogSchema.parse(engineeringCatalog);
const revisions = harnessRevisionsSchema.parse(engineeringRevisions);

const REVIEWER = 'mariliz.agent.code-reviewer';
const ENGINEER = 'mariliz.agent.harness-engineer';
const VERIFIER = 'mariliz.agent.verifier';

const withModules = (...ids: string[]) => ({
  ...overview,
  modules: [...overview.modules, ...ids.map((id) => ({ ...overview.modules[0]!, id, files: 3 }))]
});

const claudeModule = (...paths: string[]): MapModule => ({
  ...lojaModule,
  module: '.claude',
  members: paths.length,
  files: paths.map((path) => ({ ...lojaModule.files[0]!, path })),
  links: [],
  external: []
});

const read = (status: HarnessStatus = golden, extra: Partial<HarnessSources> = {}): HarnessSources => ({
  status,
  catalog,
  revisions,
  ...extra
});

const build = (harness: HarnessSources | null, over: Parameters<typeof sources>[0] = {}) =>
  buildBrainGraph(sources({ overview: withModules('.claude', '.spock', '.'), harness, ...over }));

const component = (
  id: string,
  files: HarnessStatus['components'][number]['files']
): HarnessStatus['components'][number] => ({
  id,
  label: id,
  kind: 'rule',
  version: '0.1.0',
  state: 'intact',
  manageable: true,
  files,
  referenceChanges: []
});

const status = (...components: HarnessStatus['components']): HarnessStatus => ({
  ...golden,
  components,
  excluded: []
});

const harnessNodes = (graph: ReturnType<typeof build>) => graph.nodes.filter((node) => node.category === 'harness');
const managing = (graph: ReturnType<typeof build>, id: string) =>
  graph.edges.filter((edge) => edge.kind === 'manages' && edge.source === nodeIds.harness(id));

describe('Harness no mapa', () => {
  it('um nó por componente aplicado e nenhum por excluído', () => {
    const graph = build(
      read({
        ...golden,
        components: golden.components.filter((item) => item.id !== VERIFIER),
        excluded: [{ id: VERIFIER, label: 'Agente verificador', manageable: true }]
      })
    );
    expect(harnessNodes(graph)).toHaveLength(golden.components.length - 1);
    expect(graph.nodes.some((node) => node.id === nodeIds.harness(VERIFIER))).toBe(false);
    expect(graph.nodes.find((node) => node.id === PROJECT_NODE_ID)?.gaps).toEqual([
      '1 componente excluído do Harness: não aparecem no mapa.'
    ]);
  });

  it('o nó traz tipo, versão, origem declarada e o que o catálogo escreveu', () => {
    const node = harnessNodes(build(read())).find((item) => item.id === nodeIds.harness(ENGINEER))!;
    expect(node.label).toBe('Agente Harness Engineer');
    expect(node.detail).toBe('Agente · versão 0.1.1');
    expect(node.origin).toBe('Lock do Harness · declarado');
    expect(node.text).toContain('proposta de como montar o Harness');
    expect(node.harness?.sheet?.tools.map((tool) => tool.name)).toEqual(['Read', 'Grep', 'Glob', 'Write']);
    expect(node.degree).toBe(0);
    expect(node.parentId).toBe(PROJECT_NODE_ID);
  });

  it('liga ao arquivo quando o módulo está aberto e ao módulo quando não', () => {
    const open = new Map([['.claude', claudeModule('.claude/agents/spock-verifier.md')]]);
    const graph = build(read(), { modules: open });

    const verifier = managing(graph, VERIFIER);
    expect(verifier.map((edge) => edge.target)).toEqual([nodeIds.file('.claude/agents/spock-verifier.md')]);

    const reviewer = managing(graph, REVIEWER);
    expect(reviewer.map((edge) => edge.target)).toEqual([nodeIds.module('.claude')]);

    const engineer = managing(graph, ENGINEER);
    expect(engineer.map((edge) => edge.target).sort()).toEqual([nodeIds.module('.claude'), nodeIds.module('.spock')]);
    const root = managing(graph, 'mariliz.ide.claude-bootstrap');
    expect(root.map((edge) => edge.target)).toEqual([nodeIds.module('.')]);
  });

  it('arquivo que nenhum módulo do índice contém vira lacuna dita no nó, sem aresta', () => {
    const graph = buildBrainGraph(
      sources({ harness: read(status(component('c', [{ path: 'fora/de/tudo.md', mode: 'file', state: 'intact' }]))) })
    );
    const node = harnessNodes(graph)[0]!;
    expect(managing(graph, 'c')).toEqual([]);
    expect(node.gaps).toEqual(['1 arquivo fica fora dos módulos que o índice conhece.']);
  });

  it('modified e missing quebram a prova e marcam o nó; kept é neutro', () => {
    const graph = build(
      read(
        status(
          component('m', [{ path: '.claude/rules/a.md', mode: 'file', state: 'modified' }]),
          component('x', [{ path: '.claude/rules/b.md', mode: 'file', state: 'missing' }]),
          component('k', [{ path: '.claude/rules/c.md', mode: 'file', state: 'kept' }]),
          component('i', [{ path: '.claude/rules/d.md', mode: 'file', state: 'intact' }])
        )
      )
    );
    const byId = (id: string) => harnessNodes(graph).find((node) => node.id === nodeIds.harness(id))!;
    expect(managing(graph, 'm')[0]?.proof).toBe('broken');
    expect(managing(graph, 'x')[0]?.proof).toBe('broken');
    expect(managing(graph, 'k')[0]?.proof).toBe('declared');
    expect(managing(graph, 'i')[0]?.proof).toBe('declared');
    expect([byId('m').outdated, byId('x').outdated, byId('k').outdated, byId('i').outdated]).toEqual([
      true,
      true,
      false,
      false
    ]);
  });

  it('o golden marca só o componente que o lock diz modificado', () => {
    const graph = build(read());
    expect(
      harnessNodes(graph)
        .filter((node) => node.outdated)
        .map((node) => node.id)
    ).toEqual([nodeIds.harness(REVIEWER)]);
  });

  it('dois arquivos no mesmo módulo dão uma aresta que resume os dois e vale o pior estado', () => {
    const graph = build(
      read(
        status(
          component('c', [
            { path: '.claude/rules/a.md', mode: 'file', state: 'intact' },
            { path: '.claude/rules/b.md', mode: 'file', state: 'modified' }
          ])
        )
      )
    );
    expect(managing(graph, 'c')).toEqual([
      expect.objectContaining({ target: nodeIds.module('.claude'), count: 2, proof: 'broken' })
    ]);
  });

  it('outOfScope não liga a nada e diz isso', () => {
    const graph = build(
      read(
        status(
          component('c', [
            { path: '.claude/rules/a.md', mode: 'file', state: 'intact' },
            { path: '/etc/hosts', mode: 'file', state: 'outOfScope' }
          ])
        )
      )
    );
    expect(managing(graph, 'c')).toHaveLength(1);
    expect(harnessNodes(graph)[0]!.gaps).toEqual([
      '1 arquivo está fora do que o Spock gerencia: o mapa não os liga a este componente.'
    ]);
    expect(harnessNodes(graph)[0]!.outdated).toBe(false);
  });

  it('sem Harness aplicado ou com lock ilegível: nenhum nó e a lacuna certa', () => {
    const notApplied = build(read({ ...golden, applied: false, components: [] }));
    expect(harnessNodes(notApplied)).toEqual([]);
    expect(notApplied.nodes.find((node) => node.id === PROJECT_NODE_ID)?.gaps).toEqual([
      'O Harness não foi aplicado neste projeto.'
    ]);

    const unreadable = build(read({ ...golden, lockReadable: false, applied: false, components: [] }));
    expect(harnessNodes(unreadable)).toEqual([]);
    expect(unreadable.nodes.find((node) => node.id === PROJECT_NODE_ID)?.gaps).toEqual([
      'O lock do Harness não pôde ser lido: o mapa não mostra o que ele aplicou.'
    ]);
  });

  it('sem leitura do lock o mapa fica como era: sem nó e sem lacuna', () => {
    for (const harness of [null, undefined]) {
      const graph = build(harness ?? null);
      expect(harnessNodes(graph)).toEqual([]);
      expect(graph.nodes.find((node) => node.id === PROJECT_NODE_ID)?.gaps).toEqual([]);
    }
  });

  it('sem catálogo ou sem revisões o nó segue, só sem a ficha e sem o histórico', () => {
    const node = harnessNodes(build(read(golden, { catalog: null, revisions: null })))[0]!;
    expect(node.harness?.sheet).toBeNull();
    expect(node.text).toBeNull();
    expect(node.harness?.revisions).toEqual({ count: 0, lastAt: null });
  });

  it('revisões: conta as que mexeram no componente, ignora as desfeitas e guarda a data da última', () => {
    const base = revisions.revisions[0]!;
    const touched = (number: number, at: string, rolledBack = false) => ({
      ...base,
      number,
      at,
      rolledBack,
      components: [{ id: REVIEWER, label: 'x', created: ['a'], updated: [], removed: [] }]
    });
    const untouched = {
      ...base,
      number: 9,
      at: '2026-12-31T00:00:00+00:00',
      components: [{ id: REVIEWER, label: 'x', created: [], updated: [], removed: [] }]
    };
    const graph = build(
      read(golden, {
        revisions: {
          ...revisions,
          revisions: [
            touched(1, '2026-10-01T12:00:00+00:00'),
            touched(2, '2026-11-01T12:00:00+00:00'),
            touched(3, '2026-12-01T12:00:00+00:00', true),
            untouched
          ]
        }
      })
    );
    const node = harnessNodes(graph).find((item) => item.id === nodeIds.harness(REVIEWER))!;
    expect(node.harness?.revisions).toEqual({ count: 2, lastAt: '2026-11-01T12:00:00+00:00' });
  });

  it('o grau do arquivo e o impacto dele não contam o Harness', () => {
    const open = new Map([['.claude', claudeModule('.claude/agents/spock-verifier.md')]]);
    const graph = build(read(), { modules: open });
    const file = graph.nodes.find((node) => node.id === nodeIds.file('.claude/agents/spock-verifier.md'))!;
    expect(file.degree).toBe(lojaModule.files[0]!.degree);
    const impact = impactOf(indexGraph(graph), file.id);
    expect(impact.direct).toEqual([]);
    expect(impact.second).toEqual([]);
  });

  it('o Harness não liga a conhecimento nem a outro componente', () => {
    const graph = build(read());
    const harnessIds = new Set(harnessNodes(graph).map((node) => node.id));
    const toKnowledge = graph.edges.filter(
      (edge) =>
        (harnessIds.has(edge.source) && !edge.target.startsWith('module:') && !edge.target.startsWith('file:')) ||
        harnessIds.has(edge.target)
    );
    expect(toKnowledge.every((edge) => edge.source === PROJECT_NODE_ID && edge.kind === 'contains')).toBe(true);
  });

  it('as lacunas do Harness como um todo vêm contadas no grafo, com o motivo', () => {
    const graph = build(
      read({
        ...status(
          component('a', [
            { path: '/etc/hosts', mode: 'file', state: 'outOfScope' },
            { path: 'fora/de/tudo.md', mode: 'file', state: 'intact' }
          ]),
          component('b', [{ path: '/etc/passwd', mode: 'file', state: 'outOfScope' }])
        ),
        excluded: [{ id: VERIFIER, label: 'Agente verificador', manageable: true }]
      })
    );
    expect(graph.harnessGaps.map(({ code, count }) => [code, count])).toEqual([
      ['harness-excluded', 1],
      ['harness-out-of-scope', 2],
      ['harness-unresolved', 1]
    ]);
    expect(build(read({ ...golden, applied: false, components: [] })).harnessGaps.map((gap) => gap.code)).toEqual([
      'harness-not-applied'
    ]);
    expect(build(null).harnessGaps).toEqual([]);
  });

  it('os indicadores contam o domínio e as lacunas do Harness', () => {
    const graph = buildBrainGraph(sources({ harness: read() }));
    const indicators = brainIndicators({ knowledge, map, registry, graph });
    expect(indicators.domains).toContain('harness');
    expect(indicators.gaps.map((gap) => gap.code)).toContain('harness-unresolved');
    const without = brainIndicators({ knowledge, map, registry, graph: build(null) });
    expect(without.domains).not.toContain('harness');
  });

  it('a Visão geral mostra o Harness, e filtrar por módulo traz o Harness que o gerencia', () => {
    const open = new Map([['.claude', claudeModule('.claude/agents/spock-verifier.md')]]);
    const graph = build(read(), { modules: open });
    const index = indexGraph(graph);

    const overviewFilters = applyViewMode(NO_FILTERS, 'overview');
    expect(overviewFilters.categories.has('harness')).toBe(true);
    expect(applyViewMode(NO_FILTERS, 'files').categories.has('harness')).toBe(false);

    const scoped = applyFilters(index, { ...NO_FILTERS, module: '.claude' }, null);
    expect(scoped.matching.has(nodeIds.harness(VERIFIER))).toBe(true);
    expect(scoped.matching.has(nodeIds.harness(REVIEWER))).toBe(true);
    expect(applyFilters(index, { ...NO_FILTERS, module: 'tests' }, null).matching.has(nodeIds.harness(VERIFIER))).toBe(
      false
    );
  });

  it('a prova de uma ligação do Harness não fala em âncora', () => {
    expect(proofLabel('manages', 'declared')).toContain('lock do Harness');
    expect(proofLabel('manages', 'broken')).toContain('alterado à mão ou ausente');
    expect(proofLabel('anchors', 'broken')).toContain('Âncora quebrada');
    expect(brokenLabel('manages')).toBe('Arquivo alterado');
    expect(brokenLabel('anchors')).toBe('Âncora quebrada');
  });
});
