import type { DecisionSummary, KnowledgeGraph, KnowledgeView, ProjectKnowledge, SharedView } from '@/shared/schema';

import { count } from '../knowledge-text';
import {
  CODE_RELATIONS,
  MODULE_ROOT,
  nodeIds,
  PROJECT_NODE_ID,
  type BrainEdge,
  type BrainEvidence,
  type BrainFileState,
  type BrainGraph,
  type BrainNode,
  type BrainProof,
  type BrainRelation
} from './brain-model';
import { filesText, knowledgeKindLabel, MODULE_ROOT_LABEL } from './brain-text';

export type MapOverview = NonNullable<KnowledgeGraph['overview']>;
export type MapModule = NonNullable<KnowledgeGraph['module']>;

/** Tudo o que o adaptador junta: o mapa do índice e as leituras que a tela do conhecimento já faz. */
export interface BrainSources {
  projectName: string;
  knowledge: ProjectKnowledge;
  overview: MapOverview;
  /** Os módulos já abertos, com os arquivos que o motor trouxe de cada um. */
  modules: ReadonlyMap<string, MapModule>;
  registry: readonly KnowledgeView[];
  shared: readonly SharedView[];
  decisions: readonly DecisionSummary[];
}

const isCodeRelation = (kind: string): kind is 'imports' | 'uses' | 'tests' =>
  (CODE_RELATIONS as readonly string[]).includes(kind);

const hasEvidence = (value: BrainEvidence) => Object.values(value).some((n) => n > 0);

/**
 * O módulo de um caminho: o maior id de módulo que é prefixo dele. Arquivo solto na raiz é do módulo `.`. Caminho que nenhum
 * módulo conhecido contém devolve nulo, e quem pergunta diz isso em vez de escolher um módulo.
 */
export function moduleOfPath(path: string, moduleIds: Iterable<string>): string | null {
  const clean = path.replace(/\\/g, '/').replace(/^\.\//, '');
  let best: string | null = null;
  let hasRoot = false;
  for (const id of moduleIds) {
    if (id === MODULE_ROOT) hasRoot = true;
    else if (clean.startsWith(`${id}/`) && (best === null || id.length > best.length)) best = id;
  }
  if (best !== null) return best;
  return hasRoot && !clean.includes('/') ? MODULE_ROOT : null;
}

const baseName = (path: string) => path.slice(path.lastIndexOf('/') + 1);

const blankNode = (
  node: Pick<BrainNode, 'id' | 'category' | 'label' | 'parentId'> & Partial<BrainNode>
): BrainNode => ({
  detail: null,
  degree: 0,
  evidence: null,
  indexedAt: null,
  outdated: false,
  gaps: [],
  file: null,
  module: null,
  text: null,
  origin: null,
  ...node
});

/** Monta o grafo da tela. Puro: a mesma entrada dá o mesmo grafo, e nada além das fontes vira nó ou aresta. */
export function buildBrainGraph(sources: BrainSources): BrainGraph {
  const { knowledge, overview } = sources;
  const nodes: BrainNode[] = [];
  const edges = new Map<string, BrainEdge>();
  const nodeById = new Map<string, BrainNode>();

  const addNode = (node: BrainNode) => {
    nodes.push(node);
    nodeById.set(node.id, node);
  };
  const addEdge = (source: string, target: string, kind: BrainRelation, proof: BrainProof, amount = 1) => {
    const id = `${source}>${target}:${kind}`;
    const known = edges.get(id);
    if (known) edges.set(id, { ...known, count: known.count + amount });
    else edges.set(id, { id, source, target, kind, proof, count: amount });
  };

  const states = new Map<string, BrainFileState>(knowledge.files.map((file) => [file.path, file.state]));
  const moduleIds = overview.modules.map((module) => module.id);
  const filesListedAll = knowledge.files.length >= knowledge.allowed;

  addNode(blankNode({ id: PROJECT_NODE_ID, category: 'project', label: sources.projectName, parentId: null }));

  const outdatedByModule = new Map<string, number>();
  for (const file of knowledge.files) {
    if (file.state !== 'outdated' && file.state !== 'pending') continue;
    const owner = moduleOfPath(file.path, moduleIds);
    if (owner !== null) outdatedByModule.set(owner, (outdatedByModule.get(owner) ?? 0) + 1);
  }

  for (const summary of overview.modules) {
    const detail = sources.modules.get(summary.id);
    const shown = detail?.files.length ?? 0;
    const gaps: string[] = [];
    if (summary.unmapped > 0) {
      gaps.push(`${filesText(summary.unmapped)} de linguagem sem extrator: o mapa não vê as relações deles.`);
    }
    if (detail?.truncated) {
      gaps.push(`A cena mostra ${shown} de ${detail.members} arquivos: os de maior grau.`);
    }
    const evidence: BrainEvidence = {
      commits: summary.commits,
      violations: summary.violations,
      anchored: summary.anchored,
      pullRequests: summary.pullRequests
    };
    addNode(
      blankNode({
        id: nodeIds.module(summary.id),
        category: 'module',
        label: summary.id === MODULE_ROOT ? MODULE_ROOT_LABEL : summary.id,
        detail: filesText(summary.files),
        parentId: PROJECT_NODE_ID,
        evidence: hasEvidence(evidence) ? evidence : null,
        indexedAt: summary.indexedAt,
        outdated: (outdatedByModule.get(summary.id) ?? 0) > 0,
        gaps,
        module: { members: summary.files, shown, internal: summary.internal, loaded: detail !== undefined }
      })
    );
    addEdge(PROJECT_NODE_ID, nodeIds.module(summary.id), 'contains', 'structure');
  }

  for (const link of overview.links) {
    if (!isCodeRelation(link.kind)) continue;
    const source = nodeIds.module(link.source);
    const target = nodeIds.module(link.target);
    if (nodeById.has(source) && nodeById.has(target)) addEdge(source, target, link.kind, 'detected', link.count);
  }

  for (const [moduleId, detail] of sources.modules) {
    const moduleNodeId = nodeIds.module(moduleId);
    if (!nodeById.has(moduleNodeId)) continue;
    for (const file of detail.files) {
      const evidence: BrainEvidence = {
        commits: file.commits,
        violations: file.violations,
        anchored: file.anchored,
        pullRequests: file.pullRequests
      };
      const state = states.get(file.path) ?? 'unknown';
      addNode(
        blankNode({
          id: nodeIds.file(file.path),
          category: 'file',
          label: baseName(file.path),
          detail: file.path,
          parentId: moduleNodeId,
          degree: file.degree,
          evidence: hasEvidence(evidence) ? evidence : null,
          indexedAt: file.indexedAt,
          outdated: state === 'outdated' || state === 'pending',
          gaps: file.unmapped
            ? [`Linguagem ${file.language} sem extrator: nenhuma relação deste arquivo foi mapeada.`]
            : [],
          file: { language: file.language, test: file.test, unmapped: file.unmapped, state }
        })
      );
      addEdge(moduleNodeId, nodeIds.file(file.path), 'contains', 'structure');
    }
  }

  for (const [, detail] of sources.modules) {
    for (const link of detail.links) {
      if (!isCodeRelation(link.kind)) continue;
      const source = nodeIds.file(link.source);
      const target = nodeIds.file(link.target);
      // Um dos lados pode ter ficado fora dos arquivos de maior grau: a relação existe, mas a cena não a mostra.
      if (nodeById.has(source) && nodeById.has(target)) addEdge(source, target, link.kind, 'detected');
    }
    for (const link of detail.external) {
      if (!isCodeRelation(link.kind)) continue;
      const file = nodeIds.file(link.file);
      const other = nodeIds.module(link.module);
      if (!nodeById.has(file) || !nodeById.has(other)) continue;
      if (link.direction === 'out') addEdge(file, other, link.kind, 'detected', link.count);
      else addEdge(other, file, link.kind, 'detected', link.count);
    }
  }

  addKnowledge(sources, nodeById, addNode, addEdge, moduleIds);
  addShared(sources, addNode, addEdge);
  addDecisions(sources, addNode, addEdge);
  addExternal(sources, addNode, addEdge);

  return { nodes, edges: [...edges.values()], linksCut: overview.linksCut, filesListedAll };
}

type AddNode = (node: BrainNode) => void;
type AddEdge = (source: string, target: string, kind: BrainRelation, proof: BrainProof, amount?: number) => void;

/** Só o conhecimento válido vira nó: candidato espera aprovação, e o que foi trocado ou invalidado já não vale. */
function addKnowledge(
  sources: BrainSources,
  nodeById: ReadonlyMap<string, BrainNode>,
  addNode: AddNode,
  addEdge: AddEdge,
  moduleIds: readonly string[]
) {
  for (const entry of sources.registry) {
    if (entry.state !== 'valid') continue;
    const id = nodeIds.knowledge(entry.id);
    const proof: BrainProof = entry.freshness === 'fresh' ? 'declared' : 'broken';
    const gaps: string[] = [];
    if (entry.freshness === 'stale') gaps.push('Pelo menos um arquivo ancorado mudou depois da aprovação.');
    if (entry.freshness === 'anchor_missing') gaps.push('Pelo menos um arquivo ancorado não existe mais.');

    let unresolved = 0;
    for (const anchor of entry.anchors) {
      const file = nodeIds.file(anchor.path.replace(/\\/g, '/'));
      if (nodeById.has(file)) {
        addEdge(id, file, 'anchors', proof);
        continue;
      }
      const owner = moduleOfPath(anchor.path, moduleIds);
      if (owner === null) unresolved += 1;
      else addEdge(id, nodeIds.module(owner), 'anchors', proof);
    }
    if (unresolved > 0) {
      gaps.push(`${count(unresolved, 'âncora aponta', 'âncoras apontam')} para fora dos módulos que o índice conhece.`);
    }

    addNode(
      blankNode({
        id,
        category: 'knowledge',
        label: entry.title,
        detail: knowledgeKindLabel(entry.kind),
        parentId: PROJECT_NODE_ID,
        indexedAt: entry.decidedAt,
        outdated: entry.freshness !== 'fresh',
        gaps,
        text: entry.text,
        origin: `${entry.origin.source} · ${entry.classification}`
      })
    );
    addEdge(PROJECT_NODE_ID, id, 'contains', 'structure');
  }
}

function addShared(sources: BrainSources, addNode: AddNode, addEdge: AddEdge) {
  for (const entry of sources.shared) {
    if (entry.demotedAt !== null) continue;
    const id = nodeIds.shared(entry.id);
    addNode(
      blankNode({
        id,
        category: 'shared',
        label: entry.title,
        detail: knowledgeKindLabel(entry.kind),
        parentId: PROJECT_NODE_ID,
        indexedAt: entry.promotedAt,
        text: entry.whatIs,
        origin: 'Biblioteca compartilhada'
      })
    );
    addEdge(PROJECT_NODE_ID, id, 'contains', 'structure');
  }
}

/** Decisão não tem âncora em arquivo no índice: fica ligada ao projeto e a nenhum código. Ligar por palavra seria palpite. */
function addDecisions(sources: BrainSources, addNode: AddNode, addEdge: AddEdge) {
  for (const decision of sources.decisions) {
    const id = nodeIds.decision(decision.id);
    addNode(
      blankNode({
        id,
        category: 'decision',
        label: decision.title,
        parentId: PROJECT_NODE_ID,
        indexedAt: decision.recordedAt,
        text: decision.rationale ? `${decision.decision}\n\n${decision.rationale}` : decision.decision,
        origin: 'Decisão registrada'
      })
    );
    addEdge(PROJECT_NODE_ID, id, 'contains', 'structure');
  }
}

function addExternal(sources: BrainSources, addNode: AddNode, addEdge: AddEdge) {
  for (const source of sources.knowledge.external) {
    const id = nodeIds.external(source.integrationId);
    const gaps: string[] = [];
    if (!source.authorized) gaps.push('Não autorizada como contexto: os itens dela não entram no índice.');
    if (source.withheld > 0) {
      gaps.push(
        `${count(source.withheld, 'item ficou', 'itens ficaram')} de fora: acima do limite ou com possível segredo.`
      );
    }
    addNode(
      blankNode({
        id,
        category: 'external',
        label: `${source.providerName} ${source.resourceName}`,
        detail: source.dataKinds.join(', '),
        parentId: PROJECT_NODE_ID,
        outdated: source.outdated > 0 || source.pending > 0,
        gaps,
        origin: 'Fonte externa vinculada'
      })
    );
    addEdge(PROJECT_NODE_ID, id, 'contains', 'structure');
  }
}
