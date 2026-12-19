import decisionList from '@contracts/fixtures/management/decision-list.json';
import knowledgeFixture from '@contracts/fixtures/engineering/knowledge.json';
import knowledgeExternal from '@contracts/fixtures/engineering/knowledge-external.json';
import graphModule from '@contracts/fixtures/engineering/knowledge-graph-module.json';
import graphOverview from '@contracts/fixtures/engineering/knowledge-graph-overview.json';
import knowledgeMap from '@contracts/fixtures/engineering/knowledge-map.json';
import registryList from '@contracts/fixtures/engineering/knowledge-registry-list.json';
import sharedList from '@contracts/fixtures/engineering/knowledge-shared-list.json';
import {
  decisionListSchema,
  knowledgeGraphSchema,
  knowledgeMapSchema,
  knowledgeRegistryListSchema,
  projectKnowledgeSchema,
  sharedListSchema,
  type KnowledgeMap,
  type KnowledgeView,
  type ProjectKnowledge
} from '@/shared/schema';

import { buildBrainGraph, type BrainSources, type MapModule, type MapOverview } from '../../domain/brain/brain-adapter';

/** Os dados dos testes do domínio: o que o motor devolveu nos goldens, sem inventar forma nenhuma. */
export const overview: MapOverview = knowledgeGraphSchema.parse(graphOverview).overview!;
export const lojaModule: MapModule = knowledgeGraphSchema.parse(graphModule).module!;
export const map: KnowledgeMap = knowledgeMapSchema.parse(knowledgeMap);
export const registry: KnowledgeView[] = knowledgeRegistryListSchema.parse(registryList).entries;
export const shared = sharedListSchema.parse(sharedList).entries;
export const decisions = decisionListSchema.parse(decisionList).decisions;

/** A leitura do conhecimento do golden, com a lista de arquivos trocada pela dos módulos do mapa. */
export const knowledge: ProjectKnowledge = {
  ...projectKnowledgeSchema.parse(knowledgeFixture),
  allowed: 2,
  files: [
    { path: 'src/Loja/Pedidos/Fechamento.cs', chars: 100, state: 'outdated' },
    { path: 'src/Loja/Frete/Tabela.cs', chars: 100, state: 'indexed' }
  ],
  external: projectKnowledgeSchema.parse({ ...knowledgeFixture, external: knowledgeExternal.external }).external
};

export function sources(overrides: Partial<BrainSources> = {}): BrainSources {
  return {
    projectName: 'Loja',
    knowledge,
    overview,
    modules: new Map([[lojaModule.module, lojaModule]]),
    registry,
    shared,
    decisions,
    ...overrides
  };
}

export const brain = (overrides: Partial<BrainSources> = {}) => buildBrainGraph(sources(overrides));
