/**
 * O modelo da exploração do Brain. É da tela: nenhum tipo daqui vem de uma biblioteca de desenho, e nenhum nó existe sem um
 * registro real por trás (o mapa do índice, o registro aprovado, a biblioteca, as decisões, as fontes externas).
 */

export type BrainCategory =
  'project' | 'module' | 'file' | 'knowledge' | 'shared' | 'decision' | 'harness' | 'external';

/** A ordem em que as categorias aparecem nas listas e nos filtros. */
export const BRAIN_CATEGORIES: readonly BrainCategory[] = [
  'project',
  'module',
  'file',
  'knowledge',
  'shared',
  'decision',
  'harness',
  'external'
];

/**
 * `contains` é estrutura (pasta tem arquivo); `imports`, `uses` e `tests` são relações de código; `anchors` liga conhecimento ao
 * código; `manages` liga um componente do Harness aos arquivos que o lock diz que ele escreveu.
 */
export type BrainRelation = 'contains' | 'imports' | 'uses' | 'tests' | 'anchors' | 'manages';

/** As relações de código: quem depende de quem. */
export const CODE_RELATIONS: readonly BrainRelation[] = ['imports', 'uses', 'tests'];

/**
 * Como o Spock sabe da ligação. `detected`: um detector leu o código. `declared`: uma pessoa aprovou a âncora. `broken`: a âncora
 * foi declarada, mas o arquivo mudou ou sumiu. `structure`: só a organização das pastas. Nada aqui é inferido por modelo.
 */
export type BrainProof = 'structure' | 'detected' | 'declared' | 'broken';

export interface BrainEvidence {
  commits: number;
  violations: number;
  anchored: number;
  pullRequests: number;
}

/** O estado do arquivo no índice, como a leitura do conhecimento o diz. */
export type BrainFileState = 'indexed' | 'outdated' | 'pending' | 'unknown';

/** O estado de um arquivo do Harness contra o lock: igual ao que foi aplicado, mantido pela pessoa, alterado, ausente ou fora do que o Spock gerencia. */
export type BrainHarnessState = 'intact' | 'kept' | 'modified' | 'outOfScope' | 'missing';

/** Um componente aplicado do Harness. Vem do lock e da ficha do catálogo, nunca de arquivo do projeto. */
export interface BrainHarness {
  kind: string;
  version: string;
  /** O pior estado entre os arquivos, como o motor o calcula. */
  state: BrainHarnessState;
  files: readonly { path: string; mode: string; state: BrainHarnessState }[];
  /** O que o catálogo deste motor tem de diferente do que a pasta Organização registrou, quando é uma regra gerada dela. */
  referenceChanges: readonly string[];
  /** Nulo quando o catálogo não pôde ser lido ou não tem ficha deste componente. */
  sheet: {
    whenItActs: string;
    reads: readonly string[];
    canChange: readonly string[];
    tools: readonly { name: string; plain: string }[];
    origin: string;
  } | null;
  /** Revisões do Harness que mexeram nele, sem as desfeitas. */
  revisions: { count: number; lastAt: string | null };
}

export interface BrainNode {
  id: string;
  category: BrainCategory;
  label: string;
  /** O caminho (arquivo e módulo) ou o tipo (conhecimento, decisão): o que ajuda a distinguir nós de mesmo nome. */
  detail: string | null;
  /** O nó que o contém: o módulo de um arquivo, o projeto de um módulo. Nulo só no projeto. */
  parentId: string | null;
  /** Relações de código do nó, como o índice as conta. Zero para o que não é código. */
  degree: number;
  evidence: BrainEvidence | null;
  /** Quando o índice leu o arquivo, ou o módulo pela última vez. */
  indexedAt: string | null;
  /** Mudou depois da indexação, ou a âncora do conhecimento já não confere com o arquivo. */
  outdated: boolean;
  /** O que o Spock não sabe sobre este nó, dito em palavras. Vazio quando não há lacuna conhecida. */
  gaps: readonly string[];
  /** Só para arquivo. */
  file: { language: string; test: boolean; unmapped: boolean; state: BrainFileState } | null;
  /** Só para módulo: quantos arquivos tem e quantos a cena trouxe (`shown < members` é o "e mais N"). */
  module: { members: number; shown: number; internal: number; loaded: boolean } | null;
  /** Só para componente do Harness. */
  harness: BrainHarness | null;
  /** Texto do registro (conhecimento, decisão) ou o que o componente do Harness faz: título é o rótulo, este é o corpo. */
  text: string | null;
  /** Fonte e classificação, como o registro as guarda. */
  origin: string | null;
}

export interface BrainEdge {
  id: string;
  source: string;
  target: string;
  kind: BrainRelation;
  proof: BrainProof;
  /** Quantos pares de arquivos a aresta resume (módulo com módulo); 1 nas demais. */
  count: number;
  /** A classe de confiança que o índice deu à relação entre dois arquivos (`extracted`, `inferred`, `declared` ou `ambiguous`). Ausente nas demais. */
  confidence?: string;
  /** Só quando `ambiguous`: os arquivos que a mesma chave alcança (a lista é curta) e quantos são de verdade. */
  candidates?: readonly string[];
  candidatesTotal?: number;
  /** Só em aresta de módulo com módulo: quantos dos pares de arquivos têm mais de um destino possível. */
  ambiguous?: number;
}

/** Uma lacuna do mapa contada uma vez, com o motivo em palavras: `code` a identifica e `count` diz quantos itens ela cobre. */
export interface BrainGap {
  code: string;
  count: number;
  text: string;
}

export interface BrainGraph {
  nodes: readonly BrainNode[];
  edges: readonly BrainEdge[];
  /** Pares de módulos que o mapa cortou do resumo, por passar do teto do motor. */
  linksCut: number;
  /** As lacunas do Harness como um todo, para os indicadores contarem o que o grafo já sabe. Vazio sem Harness lido. */
  harnessGaps: readonly BrainGap[];
  /** A leitura do conhecimento listou todos os arquivos permitidos; se não, o "desatualizado" de um módulo é só dos listados. */
  filesListedAll: boolean;
}

export const PROJECT_NODE_ID = 'project';

export const nodeIds = {
  module: (id: string) => `module:${id}`,
  file: (path: string) => `file:${path}`,
  knowledge: (id: string) => `knowledge:${id}`,
  shared: (id: string) => `shared:${id}`,
  decision: (id: string) => `decision:${id}`,
  harness: (id: string) => `harness:${id}`,
  external: (id: string) => `external:${id}`
};

export const MODULE_ROOT = '.';
