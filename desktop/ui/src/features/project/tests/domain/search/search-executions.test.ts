import executionFixture from '@contracts/fixtures/engineering/search-execution.json';
import summaryFixture from '@contracts/fixtures/engineering/search-executions-summary.json';
import { describe, expect, it } from 'vitest';

import {
  searchExecutionResultEnvelopeSchema,
  searchSummaryResultSchema,
  type SearchTracePass,
  type SearchTraceResult
} from '@/shared/schema';

import {
  channelLabel,
  deliveryState,
  formatBm25,
  formatDay,
  formatFactor,
  formatMs,
  formatScore,
  fraction,
  noResultHint,
  originLabel,
  outcomeInfo,
  queryText,
  resultChannels,
  roundFunnel,
  scoreReading
} from '../../../domain/search/search-executions';

const { execution } = searchExecutionResultEnvelopeSchema.parse(executionFixture);
const { summary } = searchSummaryResultSchema.parse(summaryFixture);
const trace = execution.trace!;

const pass = (over: Partial<SearchTracePass>): SearchTracePass => ({
  round: 'whole',
  rank: 1,
  rrf: null,
  score: 0.016393,
  lexical: null,
  symbol: null,
  coverage: null,
  weights: null,
  relation: null,
  ...over
});

const traced = (passes: SearchTracePass[]): SearchTraceResult => ({
  position: 1,
  score: 0.016393,
  fusion: passes.length > 1 ? 'rounds' : 'channels',
  passes
});

const lexical = { rank: 1, bm25: -14.475468, rrf: 1 / 61 };
const symbol = { rank: 2, tier: 'exact', rrf: 1 / 62 };

describe('Busca · unidades e formato', () => {
  it('a nota e as parcelas do RRF saem com 6 casas e nunca como percentual', () => {
    expect(formatScore(0.016593)).toBe('0,016593');
    expect(formatScore(1 / 61)).toBe('0,016393');
    expect(formatScore(0.5)).not.toContain('%');
  });

  it('o BM25 fica como o FTS5 o calcula: negativo, sem inverter o sinal', () => {
    expect(formatBm25(-14.475468)).toBe('-14,4755');
    expect(formatBm25(-0.5)).toBe('-0,5000');
  });

  it('tempo sai em milissegundos, com no máximo uma casa', () => {
    expect(formatMs(3)).toBe('3 ms');
    expect(formatMs(12.54)).toBe('12,5 ms');
    expect(formatMs(0.1)).toBe('0,1 ms');
  });

  it('peso e fator saem como o código os define', () => {
    expect(formatFactor(0.5)).toBe('0,5');
    expect(formatFactor(60)).toBe('60');
    expect(formatFactor(0.0002)).toBe('0,0002');
  });

  it('o dia vem pronto do motor e não é deslocado por fuso', () => {
    expect(formatDay('2026-12-07')).toBe('07/12/2026');
    expect(formatDay('sem data')).toBe('sem data');
  });

  it('a razão só aparece com numerador e denominador, e some sem denominador', () => {
    expect(fraction(2, 3)).toBe('2 de 3 (67%)');
    expect(fraction(0, 5)).toBe('0 de 5 (0%)');
    expect(fraction(0, 0)).toBe('0 de 0');
  });
});

describe('Busca · rótulos', () => {
  it('origem e desfecho conhecidos ganham nome, e os que a tela não conhece aparecem como vieram', () => {
    expect(originLabel('ide.search')).toBe('IDE · search_project');
    expect(originLabel('nova.origem')).toBe('nova.origem');
    expect(outcomeInfo('withheld')).toMatchObject({ label: 'Tudo retido', tone: 'warning' });
    expect(outcomeInfo('novo')).toMatchObject({ label: 'novo', tone: 'neutral' });
  });

  it('sem o texto da consulta, a linha diz o tamanho dela e que o texto não foi guardado', () => {
    expect(queryText({ query: 'romaneio de despacho', queryLength: 20 })).toBe('romaneio de despacho');
    expect(queryText({ query: null, queryLength: 20 })).toBe('Texto não guardado (20 caracteres)');
    expect(queryText({ query: null, queryLength: 1 })).toBe('Texto não guardado (1 caractere)');
  });

  it('o resumo de "sem resultado" separa nada casou de tudo retido', () => {
    expect(noResultHint(summary)).toBe('Das buscas feitas num índice: 1 em que nada casou, 1 em que tudo foi retido.');
    expect(noResultHint({ ...summary, noResult: { executions: 0, searched: 0 } })).toBe(
      'Nenhuma busca guardada consultou um índice.'
    );
  });

  it('o estado de um trecho distingue retido, defasado e dependente de arquivo que mudou', () => {
    const base = execution.results[0]!;
    expect(deliveryState(base)).toEqual({ label: 'Entregue', tone: 'success', detail: null });
    expect(deliveryState({ ...base, delivered: false }).label).toBe('Retido');
    expect(deliveryState({ ...base, stale: true }).label).toBe('Entregue, defasado');
    expect(deliveryState({ ...base, staleVia: 2 }).detail).toBe(
      'Depende de 2 arquivos que mudaram depois da indexação.'
    );
  });
});

describe('Busca · leitura do rastro', () => {
  it('os canais de um resultado saem das rodadas em que ele apareceu', () => {
    expect(resultChannels(trace.results[0]!)).toBe('lexical');
    expect(resultChannels(traced([pass({ symbol })]))).toBe('symbol');
    expect(resultChannels(traced([pass({ lexical, symbol })]))).toBe('both');
    // Lexical numa rodada e símbolos na outra: os dois canais acharam o trecho.
    expect(resultChannels(traced([pass({ lexical }), pass({ round: 'names', symbol })]))).toBe('both');
    expect(resultChannels(traced([pass({ relation: { injectedBy: 'src/A.cs' } })]))).toBe('map');
    expect(resultChannels(traced([pass({ relation: { injectedBy: null } })]))).toBe('map');
    expect(resultChannels(traced([pass({})]))).toBe('unknown');
    expect(channelLabel('both')).toBe('Lexical e símbolos');
  });

  it('o caminho dos candidatos fecha a conta com as contagens do rastro', () => {
    const round = {
      ...trace.rounds[0]!,
      candidates: { lexical: 50, symbol: 12, fused: 55, injected: 2 },
      dropped: { technology: 3, perFile: 9, beyondLimit: 35 },
      returned: 10
    };
    const steps = roundFunnel(round, 50, 2);
    const value = (label: string) => steps.find((step) => step.label === label)!.value;

    expect(steps.map((step) => step.kind)).toEqual(['in', 'in', 'total', 'in', 'out', 'out', 'out', 'total']);
    const out = steps.filter((step) => step.kind === 'out').reduce((sum, step) => sum + step.value, 0);
    expect(value('Trechos distintos depois da fusão') + value('Incluídos pelo mapa estrutural') - out).toBe(
      value('Devolvidos pela rodada')
    );
    expect(steps[0]!.hint).toBe('teto de 50 por canal');
    expect(steps[5]!.hint).toBe('no máximo 2 trechos do mesmo arquivo');
  });

  it('a leitura da nota muda com o tipo de fusão', () => {
    expect(scoreReading('channels')).toContain('parcela do canal lexical + parcela do canal de símbolos');
    expect(scoreReading('rounds')).toContain('soma da parcela de cada rodada');
  });
});
