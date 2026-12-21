import { count } from '../knowledge-text';
import type { BrainCategory, BrainProof, BrainRelation } from './brain-model';

export const CATEGORY_LABEL: Record<BrainCategory, string> = {
  project: 'Projeto',
  module: 'Módulo',
  file: 'Arquivo',
  knowledge: 'Conhecimento aprovado',
  shared: 'Biblioteca compartilhada',
  decision: 'Decisão',
  harness: 'Harness',
  external: 'Fonte externa'
};

export const CATEGORY_PLURAL: Record<BrainCategory, string> = {
  project: 'Projeto',
  module: 'Módulos',
  file: 'Arquivos',
  knowledge: 'Conhecimento aprovado',
  shared: 'Biblioteca compartilhada',
  decision: 'Decisões',
  harness: 'Harness',
  external: 'Fontes externas'
};

/** O que a relação diz, lida do lado de quem aponta. */
export const RELATION_LABEL: Record<BrainRelation, string> = {
  contains: 'contém',
  imports: 'importa',
  uses: 'usa',
  tests: 'testa',
  anchors: 'ancora em',
  manages: 'gerencia'
};

/** Do lado de quem é apontado. */
export const RELATION_INVERSE_LABEL: Record<BrainRelation, string> = {
  contains: 'contido em',
  imports: 'importado por',
  uses: 'usado por',
  tests: 'testado por',
  anchors: 'ancorado por',
  manages: 'gerenciado por'
};

export const PROOF_LABEL: Record<BrainProof, string> = {
  structure: 'Organização das pastas',
  detected: 'Detectada no código',
  declared: 'Declarada por uma pessoa (âncora aprovada)',
  broken: 'Âncora quebrada: o arquivo mudou ou sumiu depois da aprovação'
};

const HARNESS_PROOF_LABEL: Partial<Record<BrainProof, string>> = {
  declared: 'Declarada pelo lock do Harness: uma pessoa aprovou a aplicação',
  broken: 'Arquivo alterado à mão ou ausente depois que o Harness o aplicou'
};

/** O que a prova de uma ligação diz, pelo tipo dela: a âncora de um conhecimento e o lock do Harness provam coisas diferentes. */
export const proofLabel = (kind: BrainRelation, proof: BrainProof) =>
  (kind === 'manages' ? HARNESS_PROOF_LABEL[proof] : undefined) ?? PROOF_LABEL[proof];

const CONFIDENCE_LABEL: Record<string, string> = {
  extracted: 'extraída do texto',
  inferred: 'inferida',
  declared: 'declarada',
  ambiguous: 'ambígua'
};

/** A classe de confiança de uma relação, em palavras; uma classe que a tela ainda não conhece aparece como veio do motor. */
export const confidenceLabel = (confidence: string) => CONFIDENCE_LABEL[confidence] ?? confidence;

const fileName = (path: string) => path.slice(path.lastIndexOf('/') + 1);

/**
 * O que a ambiguidade de uma relação diz: no arquivo, os destinos possíveis (a lista é curta, e o resto vem em "e mais N"); entre
 * módulos, quantos pares têm mais de um destino. Nulo quando a relação não é ambígua.
 */
export function ambiguityText(edge: {
  confidence?: string;
  candidates?: readonly string[];
  candidatesTotal?: number;
  ambiguous?: number;
}): string | null {
  if (edge.confidence === 'ambiguous') {
    const shown = edge.candidates ?? [];
    if (shown.length === 0) return 'Mais de um arquivo pode ser o destino.';
    const more = Math.max(0, (edge.candidatesTotal ?? shown.length) - shown.length);
    return `Pode ser ${shown.map(fileName).join(', ')}${more > 0 ? ` e mais ${more}` : ''}.`;
  }
  if ((edge.ambiguous ?? 0) > 0) {
    const pairs = edge.ambiguous ?? 0;
    return `${pairs} ${pairs === 1 ? 'par tem' : 'pares têm'} mais de um destino possível.`;
  }
  return null;
}

/** O aviso curto de uma ligação rompida. */
export const brokenLabel = (kind: BrainRelation) => (kind === 'manages' ? 'Arquivo alterado' : 'Âncora quebrada');

const KNOWLEDGE_KIND_LABEL: Record<string, string> = {
  pattern: 'Padrão',
  'known-problem': 'Problema conhecido',
  'business-rule': 'Regra de negócio',
  convention: 'Convenção'
};

/** Um tipo que a tela ainda não conhece aparece como veio do motor. */
export const knowledgeKindLabel = (kind: string) => KNOWLEDGE_KIND_LABEL[kind] ?? kind;

const HARNESS_KIND_LABEL: Record<string, string> = {
  agent: 'Agente',
  skill: 'Skill',
  rule: 'Regra',
  hook: 'Hook',
  tool: 'Ferramenta',
  config: 'Configuração',
  specification: 'Estrutura de especificação'
};

/** Um tipo de componente que a tela ainda não conhece aparece como veio do motor. */
export const harnessKindLabel = (kind: string) => HARNESS_KIND_LABEL[kind] ?? kind;

export const MODULE_ROOT_LABEL = '(raiz do projeto)';

export const filesText = (n: number) => count(n, 'arquivo', 'arquivos');
