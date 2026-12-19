import type { KnowledgeSearchHit } from '@/shared/schema';

import type { KnowledgeAreaId } from './knowledge-areas';

interface FindArea {
  label: string;
  /** A área do Conhecimento onde o item aparece por inteiro; nulo quando não há tela própria. */
  opensIn: KnowledgeAreaId | null;
}

/** As áreas do índice, pelo nome que o motor dá em `kind`. A ordem é a das opções de filtro. */
const FIND_AREAS: Readonly<Record<string, FindArea>> = {
  file: { label: 'Arquivos', opensIn: null },
  decision: { label: 'Decisões', opensIn: 'decisions' },
  knowledge: { label: 'Conhecimento aprovado', opensIn: 'approved' },
  shared: { label: 'Biblioteca compartilhada', opensIn: 'library' },
  reference: { label: 'Referências', opensIn: null },
  analysis: { label: 'Análise da arquitetura', opensIn: null },
  activity: { label: 'Histórico do git', opensIn: null },
  work: { label: 'Trabalho do Spock', opensIn: null }
};

/** Todas as áreas que a busca do Conhecimento pede ao motor. */
export const FIND_AREA_KINDS: readonly string[] = Object.keys(FIND_AREAS);

/** Um `kind` que este código ainda não conhece aparece com o próprio nome, nunca escondido. */
export const findAreaLabel = (kind: string): string => FIND_AREAS[kind]?.label ?? kind;

export const findAreaOpensIn = (kind: string): KnowledgeAreaId | null => FIND_AREAS[kind]?.opensIn ?? null;

export interface FindAreaCount {
  kind: string;
  label: string;
  count: number;
}

/** Quantos dos trechos achados são de cada área, na ordem das áreas; só as que têm algum. */
export function findAreaCounts(hits: readonly KnowledgeSearchHit[]): FindAreaCount[] {
  const counts = new Map<string, number>();
  for (const hit of hits) counts.set(hit.kind, (counts.get(hit.kind) ?? 0) + 1);
  const known = FIND_AREA_KINDS.filter((kind) => counts.has(kind));
  const unknown = [...counts.keys()].filter((kind) => !FIND_AREAS[kind]).sort();
  return [...known, ...unknown].map((kind) => ({ kind, label: findAreaLabel(kind), count: counts.get(kind)! }));
}

export const filterByFindArea = (hits: readonly KnowledgeSearchHit[], kind: string | null): KnowledgeSearchHit[] =>
  kind === null ? [...hits] : hits.filter((hit) => hit.kind === kind);

/** O que identifica o trecho para a pessoa: o título dele nas áreas que não são arquivo, o caminho nos arquivos. */
export function findHitTitle(hit: KnowledgeSearchHit): string {
  if (hit.kind === 'file') return hit.path;
  return hit.heading.trim() !== '' ? hit.heading : hit.path;
}
