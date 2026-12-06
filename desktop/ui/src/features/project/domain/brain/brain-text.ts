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
