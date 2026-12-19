import listFixture from '@contracts/fixtures/engineering/search-executions-list.json';
import { describe, expect, it } from 'vitest';

import { searchExecutionListSchema, type SearchExecutionSummary } from '@/shared/schema';

import {
  ALL,
  NO_FILTER,
  PAGE_SIZE,
  facetOptions,
  filterExecutions,
  fold,
  isFiltering,
  listStatus,
  pageOf,
  withoutText
} from '../../../domain/search/search-execution-list';

const template = searchExecutionListSchema.parse(listFixture).executions[0]!;

// Buscas sintéticas, só para estes testes: o que muda é o desfecho, a origem e o texto.
const make = (index: number, over: Partial<SearchExecutionSummary> = {}): SearchExecutionSummary => ({
  ...template,
  id: `srch-synthetic-${String(index).padStart(4, '0')}`,
  executedAt: new Date(Date.UTC(2026, 11, 7, 12, 0, 0) - index * 60_000).toISOString(),
  ...over
});

const sample: SearchExecutionSummary[] = [
  make(0, { outcome: 'delivered', origin: 'ide.search', query: 'Cálculo de frete' }),
  make(1, { outcome: 'delivered', origin: 'app.search', query: 'romaneio de despacho' }),
  make(2, { outcome: 'empty', origin: 'ide.search', query: 'xilofone' }),
  make(3, { outcome: 'withheld', origin: 'app.search', query: null }),
  make(4, { outcome: 'failed', origin: 'ide.promptBrief', query: 'CALCULO do imposto' })
];

const ids = (list: readonly SearchExecutionSummary[]) => list.map((item) => item.id.slice(-1));

describe('fold', () => {
  it('ignora maiúscula, acento e espaço nas pontas', () => {
    expect(fold('  CÁLCULO  ')).toBe('calculo');
    expect(fold('Decisão')).toBe('decisao');
  });
});

describe('filterExecutions', () => {
  it('sem filtro devolve tudo, na ordem', () => {
    expect(filterExecutions(sample, NO_FILTER)).toEqual(sample);
    expect(isFiltering(NO_FILTER)).toBe(false);
  });

  it('filtra por desfecho, por origem e pelos dois juntos', () => {
    expect(ids(filterExecutions(sample, { ...NO_FILTER, outcome: 'delivered' }))).toEqual(['0', '1']);
    expect(ids(filterExecutions(sample, { ...NO_FILTER, origin: 'ide.search' }))).toEqual(['0', '2']);
    expect(ids(filterExecutions(sample, { outcome: 'delivered', origin: 'ide.search', text: '' }))).toEqual(['0']);
    expect(isFiltering({ ...NO_FILTER, outcome: 'delivered' })).toBe(true);
  });

  it('o texto casa pedaço da consulta, sem distinguir maiúscula nem acento', () => {
    expect(ids(filterExecutions(sample, { ...NO_FILTER, text: 'calculo' }))).toEqual(['0', '4']);
    expect(ids(filterExecutions(sample, { ...NO_FILTER, text: 'DESPACHO' }))).toEqual(['1']);
  });

  it('busca sem texto guardado nunca casa com um texto, e texto só com espaço não filtra', () => {
    expect(filterExecutions(sample, { ...NO_FILTER, text: 'null' })).toEqual([]);
    expect(filterExecutions(sample, { ...NO_FILTER, text: '   ' })).toEqual(sample);
    expect(isFiltering({ ...NO_FILTER, text: '   ' })).toBe(false);
    expect(withoutText(sample)).toBe(1);
  });

  it('um filtro sem nenhuma busca devolve lista vazia', () => {
    expect(filterExecutions(sample, { outcome: 'empty', origin: 'app.search', text: '' })).toEqual([]);
  });
});

describe('facetOptions', () => {
  it('lista os desfechos que existem, na ordem da tela, cada um com a contagem sob os outros critérios', () => {
    const options = facetOptions(sample, NO_FILTER, 'outcome');
    expect(options.map((option) => [option.value, option.count])).toEqual([
      ['delivered', 2],
      ['empty', 1],
      ['withheld', 1],
      ['failed', 1]
    ]);
    expect(options[0]!.label).toBe('Entregou');
  });

  it('a opção não some quando os outros critérios a zeram: fica com contagem 0', () => {
    const options = facetOptions(sample, { ...NO_FILTER, origin: 'app.search' }, 'outcome');
    expect(options.map((option) => [option.value, option.count])).toEqual([
      ['delivered', 1],
      ['empty', 0],
      ['withheld', 1],
      ['failed', 0]
    ]);
  });

  it('a contagem de um critério não leva em conta a escolha dele mesmo', () => {
    // Com "Entregou" escolhido, as outras opções de desfecho ainda dizem quantas daria cada uma.
    const options = facetOptions(sample, { ...NO_FILTER, outcome: 'delivered' }, 'outcome');
    expect(options.find((option) => option.value === 'empty')!.count).toBe(1);
  });

  it('origens saem em ordem alfabética do rótulo, com o rótulo da tela, e o texto também conta', () => {
    const options = facetOptions(sample, { ...NO_FILTER, text: 'calculo' }, 'origin');
    expect(options.map((option) => option.label)).toEqual([
      'Aplicativo · busca por conteúdo',
      'IDE · resumo do pedido',
      'IDE · search_project'
    ]);
    expect(options.map((option) => option.count)).toEqual([0, 1, 1]);
  });

  it('um desfecho que a tela não conhece vai para o fim com o nome como veio', () => {
    const odd = [...sample, make(5, { outcome: 'novo-desfecho' })];
    const options = facetOptions(odd, NO_FILTER, 'outcome');
    expect(options.at(-1)).toMatchObject({ value: 'novo-desfecho', label: 'novo-desfecho', count: 1 });
  });
});

describe('pageOf', () => {
  const numbers = Array.from({ length: 60 }, (_, index) => index + 1);

  it('corta a lista em páginas de 25 e diz de onde a onde vai', () => {
    expect(PAGE_SIZE).toBe(25);
    const first = pageOf(numbers, 1);
    expect(first).toMatchObject({ page: 1, pages: 3, from: 1, to: 25, total: 60 });
    expect(first.items).toHaveLength(25);
    expect(pageOf(numbers, 2).items[0]).toBe(26);
    const last = pageOf(numbers, 3);
    expect(last).toMatchObject({ page: 3, from: 51, to: 60 });
    expect(last.items).toHaveLength(10);
  });

  it('uma página fora do que existe vira a mais próxima, nunca uma página vazia', () => {
    expect(pageOf(numbers, 99).page).toBe(3);
    expect(pageOf(numbers, 0).page).toBe(1);
    expect(pageOf(numbers, -4).page).toBe(1);
    expect(pageOf(numbers, Number.NaN).page).toBe(1);
    expect(pageOf(numbers, 2.9).page).toBe(2);
  });

  it('a lista vazia tem uma página e nenhuma posição', () => {
    expect(pageOf([], 1)).toMatchObject({ items: [], page: 1, pages: 1, from: 0, to: 0, total: 0 });
  });

  it('a lista exata no tamanho da página não cria uma página a mais', () => {
    expect(pageOf(numbers.slice(0, 25), 1).pages).toBe(1);
    expect(pageOf(numbers.slice(0, 26), 1).pages).toBe(2);
  });

  it('aceita outro tamanho de página', () => {
    expect(pageOf(numbers, 2, 10)).toMatchObject({ page: 2, pages: 6, from: 11, to: 20 });
  });
});

describe('listStatus', () => {
  const page = (total: number, requested = 1) =>
    pageOf(
      Array.from({ length: total }, (_, index) => index),
      requested
    );

  it('sem filtro diz quantas aparecem e, quando há mais guardadas que recebidas, quantas são', () => {
    expect(listStatus(page(60), 60, false)).toBe('Buscas 1 a 25 de 60. Página 1 de 3.');
    expect(listStatus(page(60), 330, false)).toBe('Buscas 1 a 25 de 60 (330 guardadas). Página 1 de 3.');
  });

  it('com filtro diz de quantas guardadas saíram', () => {
    expect(listStatus(page(7), 60, true)).toBe('Buscas 1 a 7 de 7, entre 60 guardadas. Página 1 de 1.');
    expect(listStatus(page(1), 1, true)).toBe('Buscas 1 a 1 de 1, entre 1 guardada. Página 1 de 1.');
  });

  it('sem nenhuma busca no filtro, diz isso em vez de "0 a 0"', () => {
    expect(listStatus(page(0), 60, true)).toBe('Nenhuma busca neste filtro, entre 60 guardadas.');
    expect(listStatus(page(0), 0, false)).toBe('Nenhuma busca.');
  });

  it('a última página diz o intervalo certo', () => {
    expect(listStatus(page(60, 3), 60, false)).toBe('Buscas 51 a 60 de 60. Página 3 de 3.');
  });
});

describe('ALL', () => {
  it('é o valor de "sem filtro" nos dois critérios', () => {
    expect(NO_FILTER).toEqual({ outcome: ALL, origin: ALL, text: '' });
  });
});
