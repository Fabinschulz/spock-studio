import type { SearchExecutionSummary } from '@/shared/schema';
import { plural } from '@/shared/utils';

import { OUTCOME_ORDER, originLabel, outcomeInfo } from './search-executions';

/**
 * Filtro e paginação da lista de buscas guardadas. Tudo roda sobre as buscas que o motor devolveu: aqui só se escolhe quais
 * linhas aparecem, nada é recalculado. Os números do resumo continuam sendo os de todas as guardadas, com ou sem filtro.
 */

export const PAGE_SIZE = 25;

export const ALL = 'all';

export interface ExecutionFilter {
  /** `all` ou um desfecho do registro. */
  outcome: string;
  /** `all` ou uma origem do registro. */
  origin: string;
  /** Pedaço do texto da consulta, sem distinguir maiúscula nem acento. */
  text: string;
}

export const NO_FILTER: ExecutionFilter = { outcome: ALL, origin: ALL, text: '' };

/** Minúscula e sem acento, para "decisão" achar "Decisao". */
export const fold = (value: string): string =>
  value.normalize('NFD').replace(/\p{M}/gu, '').toLocaleLowerCase('pt-BR').trim();

type Facet = 'outcome' | 'origin';

export const isFiltering = (filter: ExecutionFilter): boolean =>
  filter.outcome !== ALL || filter.origin !== ALL || fold(filter.text) !== '';

/** `skip` ignora um dos critérios: é como se conta quantas buscas cada opção daria sem a escolha atual dela. */
function matches(execution: SearchExecutionSummary, filter: ExecutionFilter, skip?: Facet): boolean {
  if (skip !== 'outcome' && filter.outcome !== ALL && execution.outcome !== filter.outcome) return false;
  if (skip !== 'origin' && filter.origin !== ALL && execution.origin !== filter.origin) return false;
  const text = fold(filter.text);
  if (text === '') return true;
  // Busca sem texto guardado não tem o que casar: nunca entra num filtro por texto.
  return execution.query !== null && fold(execution.query).includes(text);
}

export const filterExecutions = (
  executions: readonly SearchExecutionSummary[],
  filter: ExecutionFilter
): SearchExecutionSummary[] => executions.filter((execution) => matches(execution, filter));

export interface FacetOption {
  value: string;
  label: string;
  /** Quantas buscas a opção daria com os outros dois critérios em vigor. */
  count: number;
}

/**
 * As opções de um critério: todos os valores que existem nas buscas guardadas, mesmo os que o filtro de agora zera (a
 * opção não some, fica com contagem 0), cada um com a contagem sob os outros critérios.
 */
export function facetOptions(
  executions: readonly SearchExecutionSummary[],
  filter: ExecutionFilter,
  facet: Facet
): FacetOption[] {
  const present = [...new Set(executions.map((execution) => execution[facet]))];
  const label = facet === 'outcome' ? (value: string) => outcomeInfo(value).label : originLabel;
  const rank = (value: string): number => {
    const index = (OUTCOME_ORDER as readonly string[]).indexOf(value);
    return index === -1 ? OUTCOME_ORDER.length : index;
  };
  const ordered =
    facet === 'outcome'
      ? present.sort((a, b) => rank(a) - rank(b) || a.localeCompare(b))
      : present.sort((a, b) => label(a).localeCompare(label(b), 'pt-BR'));
  return ordered.map((value) => ({
    value,
    label: label(value),
    count: executions.filter((execution) => execution[facet] === value && matches(execution, filter, facet)).length
  }));
}

/** Quantas buscas do filtro não têm texto guardado: com um texto digitado, essas ficam de fora sem poder casar. */
export const withoutText = (executions: readonly SearchExecutionSummary[]): number =>
  executions.filter((execution) => execution.query === null).length;

export interface Page<T> {
  items: T[];
  /** A página mostrada, de 1 em diante, já dentro do que existe. */
  page: number;
  pages: number;
  /** A primeira e a última posição mostradas, de 1 em diante; zeros sem nenhuma linha. */
  from: number;
  to: number;
  total: number;
}

/** Uma página da lista. Uma página fora do que existe (a lista encolheu) vira a mais próxima, nunca uma página vazia. */
export function pageOf<T>(items: readonly T[], requested: number, size: number = PAGE_SIZE): Page<T> {
  const pages = Math.max(1, Math.ceil(items.length / size));
  const page = Math.min(Math.max(1, Math.trunc(requested) || 1), pages);
  const start = (page - 1) * size;
  const slice = items.slice(start, start + size);
  return {
    items: slice,
    page,
    pages,
    from: slice.length === 0 ? 0 : start + 1,
    to: start + slice.length,
    total: items.length
  };
}

/** O que a lista diz sobre si mesma: quantas aparecem de quantas, e de qual filtro. Lido em voz alta a cada mudança. */
export function listStatus(page: Page<unknown>, stored: number, filtering: boolean): string {
  if (page.total === 0) {
    return filtering
      ? `Nenhuma busca neste filtro, entre ${plural(stored, 'guardada', 'guardadas')}.`
      : 'Nenhuma busca.';
  }
  const shown = `Buscas ${page.from} a ${page.to} de ${page.total}`;
  const scope = filtering
    ? `, entre ${plural(stored, 'guardada', 'guardadas')}`
    : stored > page.total
      ? ` (${plural(stored, 'guardada', 'guardadas')})`
      : '';
  return `${shown}${scope}. Página ${page.page} de ${page.pages}.`;
}
