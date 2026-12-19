import type { KnowledgeSearchCounts, KnowledgeSearchHit } from '@/shared/schema';

import type { KnowledgeAreaId } from './knowledge-areas';
import { count as plural } from './knowledge-text';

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
  /** A contagem do índice parou na janela: há ao menos `count` trechos na área. */
  atLeast: boolean;
}

/**
 * Os números dos chips de área, como o índice os contou (não uma conta sobre os dez trechos recebidos): na ordem das áreas, só as que têm algum
 * trecho. Uma área que a interface ainda não conhece vem depois das outras, com o próprio nome.
 */
export function findAreaCounts(counts: KnowledgeSearchCounts | undefined): FindAreaCount[] {
  if (!counts) return [];
  const position = (kind: string): number => {
    const at = FIND_AREA_KINDS.indexOf(kind);
    return at === -1 ? FIND_AREA_KINDS.length : at;
  };
  return counts.areas
    .filter((item) => item.count > 0)
    .toSorted((a, b) => position(a.area) - position(b.area) || a.area.localeCompare(b.area))
    .map((item) => ({ kind: item.area, label: findAreaLabel(item.area), count: item.count, atLeast: item.atLeast }));
}

/** O número do chip: com o sinal de mais quando o índice parou de contar. */
export const findCountText = (item: Pick<FindAreaCount, 'count' | 'atLeast'>): string =>
  item.atLeast ? `${item.count}+` : String(item.count);

/** O que os números dos chips são e até onde vão, em linguagem simples. */
export const findCountsNote = (window: number): string =>
  `Cada número conta os trechos da área que casam com o texto, até ${window}; onde aparece o sinal de mais, há mais do que o contado.`;

interface FindNoteInput {
  /** Quantos trechos a lista mostra. */
  shown: number;
  /** O teto de trechos por busca. */
  limit: number;
  /** A área escolhida; nulo na visão de todas as áreas juntas. */
  area: string | null;
  /** Quantas áreas têm trecho que case com o texto, segundo o índice. */
  areas: number;
  /** A área de histórico do git tem trechos: ela só entra na lista quando é escolhida. */
  hasHistory: boolean;
  /** Trechos que o motor reteve: cada um ocupou uma das vagas, então a lista pode vir menor que o teto sem ter acabado o que casa. */
  withheld?: number;
}

/** O que a lista mostra e por quê, sem prometer o que o índice não calculou. */
export function findResultsNote({ shown, limit, area, areas, hasHistory, withheld = 0 }: FindNoteInput): string {
  const label = area === null ? null : findAreaLabel(area);
  if (shown === 0) {
    if (label !== null) return `Nada em ${label} tem esse texto.`;
    return areas > 0
      ? 'Nenhum trecho do topo tem esse texto. Escolha uma área para ver o que o índice achou nela.'
      : 'Nada no índice tem esse texto.';
  }
  // O trecho retido ocupou uma vaga: com ele a busca chegou ao teto, e dizer só "N trechos com esse texto" esconderia que há mais.
  const full = shown + Math.max(withheld, 0) >= limit;
  if (!full) return `${plural(shown, 'trecho', 'trechos')}${label === null ? '' : ` em ${label}`} com esse texto.`;
  const best = shown < limit ? `${shown} dos ${limit} melhores trechos` : `os ${limit} melhores trechos`;
  if (label !== null) return `Mostrando ${best} de ${label}. Um texto mais específico mostra outros.`;
  const choose = areas > 1 ? ` Escolha uma área para ver os ${limit} melhores só dela.` : '';
  const history = hasHistory ? ' O histórico do git só aparece quando a área dele é escolhida.' : '';
  return `Mostrando ${best} de todas as áreas juntas.${choose}${history}`;
}

/**
 * O aviso dos trechos que casaram e o motor não entregou. O motor devolve só o total (`withheld`), sem dizer o motivo de cada um, então a frase
 * lista os motivos possíveis em vez de afirmar um. Esses trechos já estão fora da lista, mas os números dos chips vêm do índice, antes da
 * conferência, e podem contá-los. Vazio quando nada foi retido.
 */
export function findWithheldNote(withheld: number): string {
  if (withheld <= 0) return '';
  const subject =
    withheld === 1
      ? '1 trecho entre os melhores resultados não aparece'
      : `${withheld} trechos entre os melhores resultados não aparecem`;
  return `${subject} na lista por um destes motivos: o item saiu das regras do projeto, não existe mais, passou a ter um possível segredo ou vem de uma fonte externa que a busca não mostra. Os números das áreas podem ${withheld === 1 ? 'incluí-lo' : 'incluí-los'}.`;
}

/** O que identifica o trecho para a pessoa: o título dele nas áreas que não são arquivo, o caminho nos arquivos. */
export function findHitTitle(hit: KnowledgeSearchHit): string {
  if (hit.kind === 'file') return hit.path;
  return hit.heading.trim() !== '' ? hit.heading : hit.path;
}
