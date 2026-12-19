import runFixture from '@contracts/fixtures/engineering/search-evals-run.json';
import { describe, expect, it } from 'vitest';

import { searchEvalRunSchema } from '@/shared/schema';

import {
  changeSince,
  hitRateReading,
  mrrReading,
  precisionReading,
  previousComparable,
  recallReading,
  runGlanceSummary
} from '../../../domain/search/search-metric-reading';

const run = searchEvalRunSchema.parse(runFixture.run);
const headline = run.summary.at.reduce((best, item) => (item.k > best.k ? item : best));

describe('leitura das métricas do gabarito', () => {
  it('o Recall diz a média, quantas perguntas tiveram todos os esperados e não cria faixa de bom ou ruim', () => {
    const text = recallReading(run, headline.k);

    expect(text.reading).toContain(`entre as ${headline.k} primeiras posições`);
    expect(text.reading).toMatch(/\d+ de \d+ perguntas? tiveram todos/);
    expect(text.references.map((reference) => reference.at)).toEqual(['0,000', '1,000']);
    expect(JSON.stringify([text.reading, text.references])).not.toMatch(/\bbom\b|\bruim\b|\bboa\b|%/i);
  });

  it('o Hit Rate conta as perguntas com acerto direto do resumo', () => {
    const text = hitRateReading(run, headline.k);

    expect(text.reading).toContain(`${headline.hits} de`);
    expect(text.limits).toMatch(/um acerto basta/i);
  });

  it('o MRR ancora a escala em posições e diz quantas perguntas tiveram o esperado em 1º', () => {
    const text = mrrReading(run);
    const first = run.questions.filter((question) => question.firstPosition === 1).length;

    expect(text.reading).toContain(`1º lugar em ${first} de`);
    expect(text.references.map((reference) => reference.at)).toEqual(['1,000', '0,500', '0,333', '0,000']);
  });

  it('a Precision explica o piso do gabarito e não inventa faixa de bom ou ruim', () => {
    const text = precisionReading(run, headline.k);

    expect(text.reading).toContain(`Nas ${headline.k} primeiras posições`);
    expect(text.limits).toMatch(/piso/i);
    expect(JSON.stringify([text.reading, text.meaning])).not.toMatch(/\bbom\b|\bruim\b/i);
  });

  it('o resumo de um olhar junta acertos, recall, precision e o limite da IA', () => {
    const text = runGlanceSummary(run, headline.k);

    expect(text).toContain(`${headline.hits} de`);
    expect(text).toMatch(/Recall médio/);
    expect(text).toMatch(/Precision média/);
    expect(text).toMatch(/não se a resposta final da IA/i);
    expect(text).not.toMatch(/\bbom\b|\bruim\b/i);
  });
});

describe('changeSince', () => {
  it('menos que o peso de uma pergunta não vira melhora nem piora', () => {
    const change = changeSince(0.5, 0.48, 10);

    expect(change.tone).toBe('neutral');
    expect(change.text).toMatch(/menor que o peso de uma pergunta/);
  });

  it('subir ou cair mais que uma pergunta diz a direção em texto e em tom', () => {
    expect(changeSince(0.7, 0.5, 10)).toMatchObject({ tone: 'success', text: expect.stringContaining('Subiu 0,200') });
    expect(changeSince(0.3, 0.5, 10)).toMatchObject({ tone: 'danger', text: expect.stringContaining('Caiu 0,200') });
  });

  it('sem diferença nenhuma é neutro mesmo com uma só pergunta', () => {
    expect(changeSince(1, 1, 1).tone).toBe('neutral');
  });
});

describe('previousComparable', () => {
  const at = (id: string, measuredAt: string, datasetHash = 'h1') => ({ ...run, id, measuredAt, datasetHash });

  it('pega a mais recente anterior do mesmo gabarito e ignora as de outro arquivo', () => {
    const current = at('c', '2026-12-03T00:00:00Z');
    const runs = [
      at('x', '2026-12-02T00:00:00Z', 'outro'),
      at('b', '2026-12-02T00:00:00Z'),
      at('a', '2026-12-01T00:00:00Z'),
      current
    ];

    expect(previousComparable(current, runs)?.id).toBe('b');
  });

  it('a primeira medição não tem com o que comparar', () => {
    const only = at('a', '2026-12-01T00:00:00Z');
    expect(previousComparable(only, [only])).toBeNull();
  });
});
