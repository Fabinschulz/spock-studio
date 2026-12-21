import type { KnowledgeMap, KnowledgeView, ProjectKnowledge } from '@/shared/schema';

import { count } from '../knowledge-text';
import { BRAIN_CATEGORIES, type BrainCategory, type BrainGap, type BrainGraph } from './brain-model';
import { alertCounts } from './brain-scene';
import { filesText } from './brain-text';

/**
 * O que o Brain sabe de si mesmo, sem nota: cada número vem de uma contagem do motor ou do próprio grafo. Os campos nulos são o
 * que a leitura não trouxe; a tela diz "sem dados" em vez de preencher.
 */
export interface BrainIndicators {
  /** Dos arquivos que a IA pode ler, quantos estão no índice. */
  coverage: { indexed: number; allowed: number } | null;
  freshness: { outdated: number; pending: number } | null;
  /** As categorias que têm ao menos um nó no grafo. */
  domains: BrainCategory[];
  /** Arestas provadas entre arquivos, as que o mapa conta. */
  relations: { imports: number; uses: number; tests: number; total: number } | null;
  gaps: BrainGap[];
  analysis: { indexRefreshedAt: string | null; historyReadAt: string | null };
}

interface IndicatorSources {
  knowledge: ProjectKnowledge;
  map: KnowledgeMap;
  registry: readonly KnowledgeView[];
  graph: BrainGraph;
}

function gapList({ knowledge, map, registry, graph }: IndicatorSources): BrainGap[] {
  const gaps: BrainGap[] = [];
  const add = (code: string, amount: number, text: string) => {
    if (amount > 0) gaps.push({ code, count: amount, text });
  };

  if (map.state === 'read') {
    for (const item of map.unmapped) {
      add(
        `unmapped:${item.language}`,
        item.files,
        `${filesText(item.files)} em ${item.language}: nenhum extrator liga arquivos dessa linguagem.`
      );
    }
    add(
      'dependents-cut',
      map.dependentsCut,
      `${count(map.dependentsCut, 'arquivo tem', 'arquivos têm')} dependentes demais: o índice mostra só os primeiros ${map.dependentsLimit} de cada um.`
    );
    add(
      'edges-cut',
      map.edgesCut ?? 0,
      `${count(map.edgesCut ?? 0, 'arquivo passou', 'arquivos passaram')} do teto de arestas do extrator: ${count(map.edgesDropped ?? 0, 'aresta ficou', 'arestas ficaram')} fora do mapa.`
    );
    add(
      'ambiguous-edges',
      map.ambiguous ?? 0,
      `${count(map.ambiguous ?? 0, 'relação leva', 'relações levam')} a mais de um arquivo: o mapa mostra todos os candidatos e não sabe qual é o verdadeiro.`
    );
  }
  add(
    'cut-files',
    knowledge.cut.count,
    `${count(knowledge.cut.count, 'arquivo passa', 'arquivos passam')} de ${knowledge.cut.maxChars.toLocaleString('pt-BR')} caracteres: o índice tem só o começo deles.`
  );
  add(
    'links-cut',
    graph.linksCut,
    `${count(graph.linksCut, 'par de módulos ficou', 'pares de módulos ficaram')} fora do resumo de relações por passar do teto do mapa.`
  );
  add(
    'unauthorized-sources',
    knowledge.external.filter((source) => !source.authorized).length,
    'Fontes externas vinculadas e não autorizadas: os itens delas não entram no índice.'
  );
  add(
    'candidates',
    registry.filter((entry) => entry.state === 'candidate').length,
    'Conhecimento candidato esperando aprovação: não vale como contexto até alguém aprovar.'
  );
  add(
    'broken-anchors',
    registry.filter((entry) => entry.state === 'valid' && entry.freshness !== 'fresh').length,
    'Conhecimento aprovado com âncora quebrada: o arquivo mudou ou sumiu depois da aprovação.'
  );
  return [...gaps, ...graph.harnessGaps];
}

export function brainIndicators(sources: IndicatorSources): BrainIndicators {
  const { knowledge, map, graph } = sources;
  const indexRead = knowledge.indexState === 'read';
  const present = new Set(graph.nodes.map((node) => node.category));
  return {
    coverage: indexRead ? { indexed: knowledge.indexed, allowed: knowledge.allowed } : null,
    freshness: indexRead ? { outdated: knowledge.outdated, pending: knowledge.pending } : null,
    domains: BRAIN_CATEGORIES.filter((category) => present.has(category)),
    relations:
      map.state === 'read'
        ? {
            ...map.relations,
            total: map.relations.imports + map.relations.uses + map.relations.tests
          }
        : null,
    gaps: gapList(sources),
    analysis: {
      indexRefreshedAt: knowledge.lastRefresh?.refreshedAt ?? null,
      historyReadAt: map.state === 'read' ? map.history.readAt : null
    }
  };
}

/** Uma frase que o canvas e a lista dizem do mesmo jeito: o que está na cena. */
export function brainSummary(graph: BrainGraph, relations: number | null): string {
  const modules = graph.nodes.filter((node) => node.category === 'module').length;
  const files = graph.nodes
    .filter((node) => node.category === 'module')
    .reduce((total, node) => total + (node.module?.members ?? 0), 0);
  const base = `Mapa do projeto: ${count(modules, 'módulo', 'módulos')}, ${filesText(files)}`;
  const withRelations = relations === null ? base : `${base}, ${count(relations, 'relação', 'relações')}`;
  const { violations, outdated } = alertCounts(graph);
  const alerts = [
    violations > 0 ? count(violations, 'item com violação', 'itens com violação') : null,
    outdated > 0 ? count(outdated, 'item desatualizado', 'itens desatualizados') : null
  ].filter((part): part is string => part !== null);
  return alerts.length === 0 ? withRelations : `${withRelations}. ${alerts.join(', ')}`;
}
