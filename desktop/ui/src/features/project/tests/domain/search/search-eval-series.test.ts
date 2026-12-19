import runFixture from '@contracts/fixtures/engineering/search-evals-run.json';
import { describe, expect, it } from 'vitest';

import { searchEvalRunSummarySchema, type SearchEvalRunSummary } from '@/shared/schema';

import { evalSeries, evalSeriesSummary, oneQuestionWeight } from '../../../domain/search/search-charts';

// O schema da lista descarta o campo `questions` da medição completa.
const BASE: SearchEvalRunSummary = searchEvalRunSummarySchema.parse(runFixture.run);

// Medições sintéticas, só para este teste: o que muda é a data, o gabarito, o escopo e os números.
const run = (id: string, measuredAt: string, over: Partial<SearchEvalRunSummary> = {}): SearchEvalRunSummary => ({
  ...BASE,
  id,
  measuredAt,
  ...over
});

const withNumbers = (recall: number, hitRate: number, mrr: number): Partial<SearchEvalRunSummary> => ({
  summary: {
    ...BASE.summary,
    mrr,
    at: BASE.summary.at.map((item) => (item.k === 5 ? { ...item, recall, hitRate } : item))
  }
});

describe('evalSeries', () => {
  it('põe as medições do mesmo gabarito em ordem de data, com os números de cada uma no K em destaque', () => {
    const newest = run('c', '2026-12-10T12:00:00.000Z', withNumbers(0.8, 0.9, 0.7));
    const oldest = run('a', '2026-12-08T12:00:00.000Z', withNumbers(0.4, 0.5, 0.3));
    const middle = run('b', '2026-12-09T12:00:00.000Z', withNumbers(0.6, 0.7, 0.5));

    const series = evalSeries(newest, [middle, newest, oldest])!;

    expect(series.k).toBe(5);
    expect(series.questions).toBe(BASE.summary.questions);
    expect(series.points.map((point) => point.id)).toEqual(['a', 'b', 'c']);
    expect(series.points.map((point) => point.recall)).toEqual([0.4, 0.6, 0.8]);
    expect(series.points.map((point) => point.hitRate)).toEqual([0.5, 0.7, 0.9]);
    expect(series.points.map((point) => point.mrr)).toEqual([0.3, 0.5, 0.7]);
    expect(series.excluded).toBe(0);
  });

  it('não repete a medição aberta quando ela também está na lista', () => {
    const shown = run('a', '2026-12-08T12:00:00.000Z');
    expect(evalSeries(shown, [shown])!.points).toHaveLength(1);
  });

  it('deixa de fora outro gabarito, sem contar como excluída', () => {
    const shown = run('b', '2026-12-09T12:00:00.000Z');
    const other = run('a', '2026-12-08T12:00:00.000Z', { datasetHash: 'f'.repeat(64) });

    const series = evalSeries(shown, [shown, other])!;

    expect(series.points.map((point) => point.id)).toEqual(['b']);
    expect(series.excluded).toBe(0);
  });

  it('exclui, e conta, a medição do mesmo gabarito com outro limite ou outro filtro de stack', () => {
    const shown = run('c', '2026-12-10T12:00:00.000Z', { stacks: ['dotnet', 'react'] });
    const sameStacksOtherOrder = run('b', '2026-12-09T12:00:00.000Z', { stacks: ['react', 'dotnet'] });
    const otherLimit = run('a', '2026-12-08T12:00:00.000Z', { stacks: ['dotnet', 'react'], limit: shown.limit + 5 });
    const otherStacks = run('z', '2026-12-07T12:00:00.000Z', { stacks: [] });

    const series = evalSeries(shown, [shown, sameStacksOtherOrder, otherLimit, otherStacks])!;

    expect(series.points.map((point) => point.id)).toEqual(['b', 'c']);
    expect(series.excluded).toBe(2);
  });

  it('a medição que não mediu o K em destaque fica sem valor, não em zero', () => {
    const shown = run('b', '2026-12-09T12:00:00.000Z');
    const withoutFive = run('a', '2026-12-08T12:00:00.000Z', {
      summary: { ...BASE.summary, at: BASE.summary.at.filter((item) => item.k !== 5) }
    });

    const series = evalSeries(shown, [shown, withoutFive])!;

    expect(series.points[0]).toMatchObject({ id: 'a', recall: null, hitRate: null });
    expect(series.points[1]!.recall).not.toBeNull();
  });

  it('sem nenhum K medido não há série', () => {
    const shown = run('a', '2026-12-08T12:00:00.000Z', { summary: { ...BASE.summary, at: [] } });
    expect(evalSeries(shown, [shown])).toBeNull();
  });

  it('o peso de uma pergunta é 1 dividido pelas perguntas', () => {
    const series = evalSeries(run('a', '2026-12-08T12:00:00.000Z'), [])!;
    expect(oneQuestionWeight(series)).toBeCloseTo(1 / BASE.summary.questions, 10);
    expect(oneQuestionWeight({ ...series, questions: 0 })).toBe(0);
  });
});

describe('evalSeriesSummary', () => {
  it('diz de onde a cada média foi, sem percentual, e aponta para a tabela', () => {
    const newest = run('b', '2026-12-09T12:00:00.000Z', withNumbers(0.75, 0.5, 0.25));
    const oldest = run('a', '2026-12-08T12:00:00.000Z', withNumbers(0.5, 0.5, 0.5));

    const text = evalSeriesSummary(evalSeries(newest, [oldest])!);

    expect(text).toContain('2 medições do mesmo gabarito');
    expect(text).toContain('Recall@5 foi de 0,500 para 0,750');
    expect(text).toContain('Hit Rate@5 ficou em 0,500');
    expect(text).toContain('MRR foi de 0,500 para 0,250');
    expect(text).toContain('Os números estão na tabela abaixo.');
    expect(text).not.toContain('%');
  });

  it('diz "sem medida" quando nenhuma medição tem o K', () => {
    const shown = run('b', '2026-12-09T12:00:00.000Z');
    const series = evalSeries(shown, [run('a', '2026-12-08T12:00:00.000Z')])!;
    const blank = { ...series, points: series.points.map((point) => ({ ...point, recall: null })) };
    expect(evalSeriesSummary(blank)).toContain('Recall@5 sem medida');
  });
});
