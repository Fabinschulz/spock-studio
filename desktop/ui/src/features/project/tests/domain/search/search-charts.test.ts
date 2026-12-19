import executionFixture from '@contracts/fixtures/engineering/search-execution.json';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { describe, expect, it } from 'vitest';

import {
  searchExecutionResultEnvelopeSchema,
  type SearchTrace,
  type SearchTracePass,
  type SearchTraceResult,
  type SearchTraceRound
} from '@/shared/schema';

import {
  CHART_COLOR,
  channelCounts,
  compositionSummary,
  curveSummary,
  daySeries,
  durationSummary,
  funnelStages,
  funnelSummary,
  measuredDays,
  scoreComposition,
  scoreCurve,
  scoreParts,
  volumeSummary
} from '../../../domain/search/search-charts';

const { execution } = searchExecutionResultEnvelopeSchema.parse(executionFixture);
const trace = execution.trace!;

// A parcela de RRF de uma posição, com a constante que o índice usa.
const rrf = (rank: number): number => 1 / (60 + rank);
const six = (value: number): number => Math.round(value * 1e6) / 1e6;

const pass = (over: Partial<SearchTracePass>): SearchTracePass => ({
  round: 'whole',
  rank: 1,
  rrf: null,
  score: 0,
  lexical: null,
  symbol: null,
  coverage: null,
  weights: { test: 1, comment: 1 },
  relation: null,
  ...over
});

const result = (over: Partial<SearchTraceResult>): SearchTraceResult => ({
  position: 1,
  score: 0,
  fusion: 'channels',
  passes: [],
  ...over
});

const round = (over: Partial<SearchTraceRound>): SearchTraceRound => ({ ...trace.rounds[0]!, ...over });

describe('parcelas da nota', () => {
  it('no registro do motor, o canal lexical e o desempate somam a nota final', () => {
    const parts = scoreParts(trace.results[0]!)!;

    expect(parts.lexical).toBeCloseTo(0.016393, 6);
    expect(parts.coverage).toBeCloseTo(0.0002, 6);
    expect(parts.symbol).toBe(0);
    expect(parts.map).toBe(0);
    expect((parts.lexical ?? 0) + (parts.coverage ?? 0)).toBeCloseTo(trace.results[0]!.score, 6);
  });

  it('o peso de teste multiplica as três parcelas, e a soma continua sendo a nota', () => {
    const score = (rrf(2) + rrf(5) + 0.0001) * 0.5;
    const parts = scoreParts(
      result({
        score: six(score),
        passes: [
          pass({
            lexical: { rank: 2, bm25: -3.1, rrf: rrf(2) },
            symbol: { rank: 5, tier: 'exact', rrf: rrf(5) },
            coverage: { matched: 1, total: 2, bonus: 0.0001 },
            weights: { test: 0.5, comment: 1 }
          })
        ]
      })
    )!;

    expect(parts.lexical).toBeCloseTo(rrf(2) * 0.5, 9);
    expect(parts.symbol).toBeCloseTo(rrf(5) * 0.5, 9);
    expect(parts.coverage).toBeCloseTo(0.00005, 9);
  });

  it('quem entrou pelo mapa tem a nota inteira no mapa, e o ganho de vizinho é parcela do mapa', () => {
    const injected = scoreParts(
      result({ score: 0.008197, passes: [pass({ score: 0.008197, relation: { injectedBy: 'src/a.ts' } })] })
    );
    expect(injected).toEqual({ map: 0.008197 });

    const boosted = scoreParts(
      result({
        score: six(rrf(3) + 0.004),
        passes: [pass({ lexical: { rank: 3, bm25: -2, rrf: rrf(3) }, relation: { gain: 0.004 } })]
      })
    )!;
    expect(boosted.map).toBe(0.004);
    expect(boosted.lexical).toBeCloseTo(rrf(3), 9);
  });

  it('na fusão entre rodadas, a parcela é o RRF de cada rodada e as notas de dentro delas ficam de fora', () => {
    const parts = scoreParts(
      result({
        fusion: 'rounds',
        score: six(rrf(1) + rrf(4)),
        passes: [
          pass({ round: 'whole', rrf: rrf(1), score: 0.03, lexical: { rank: 1, bm25: -9, rrf: rrf(1) } }),
          pass({ round: 'names', rank: 4, rrf: rrf(4), score: 0.02 })
        ]
      })
    );

    expect(parts).toEqual({ whole: rrf(1), names: rrf(4) });
  });

  it('devolve nulo quando as parcelas do rastro não somam a nota, em vez de desenhar o que não fecha', () => {
    const lexical = { rank: 1, bm25: -9, rrf: rrf(1) };

    expect(scoreParts(result({ score: 0.05, passes: [pass({ lexical })] }))).toBeNull();
    expect(scoreParts(result({ fusion: 'outra', score: six(rrf(1)), passes: [pass({ lexical })] }))).toBeNull();
    expect(
      scoreParts(result({ fusion: 'rounds', score: six(rrf(1)), passes: [pass({ round: 'terceira', rrf: rrf(1) })] }))
    ).toBeNull();
    expect(scoreParts(result({ score: 0, passes: [] }))).toBeNull();
  });

  it('a composição só lista as parcelas que valem algo, na ordem fixa, e separa quem não fecha', () => {
    const composition = scoreComposition([
      result({
        position: 1,
        score: six(rrf(1) + rrf(2)),
        passes: [pass({ lexical: { rank: 1, bm25: -9, rrf: rrf(1) }, symbol: { rank: 2, tier: 'exact', rrf: rrf(2) } })]
      }),
      result({ position: 2, score: 0.5, passes: [pass({ lexical: { rank: 2, bm25: -8, rrf: rrf(2) } })] }),
      result({ position: 3, score: 0.008197, passes: [pass({ score: 0.008197, relation: { injectedBy: null } })] })
    ]);

    expect(composition.keys).toEqual(['lexical', 'symbol', 'map']);
    expect(composition.rows.map((row) => row.position)).toEqual([1, 3]);
    expect(composition.skipped).toEqual([2]);
    expect(compositionSummary(composition)).toContain('Composição da nota de 2 resultados');
    expect(compositionSummary(composition)).toContain('tabela abaixo');
    expect(compositionSummary(composition)).not.toContain('%');
  });
});

describe('resultados por canal', () => {
  it('conta os resultados de cada canal na ordem fixa, com zero onde não houve', () => {
    const counts = channelCounts([
      result({ passes: [pass({ lexical: { rank: 1, bm25: -9, rrf: rrf(1) } })] }),
      result({ passes: [pass({ lexical: { rank: 2, bm25: -8, rrf: rrf(2) } })] }),
      result({
        passes: [pass({ lexical: { rank: 3, bm25: -7, rrf: rrf(3) }, symbol: { rank: 1, tier: 'exact', rrf: rrf(1) } })]
      }),
      result({ passes: [pass({ relation: { injectedBy: 'src/a.ts' } })] })
    ]);

    expect(counts.map((item) => [item.key, item.count])).toEqual([
      ['lexical', 2],
      ['symbol', 0],
      ['both', 1],
      ['map', 1]
    ]);
  });

  it('o canal não informado só aparece quando existe', () => {
    expect(channelCounts([result({ passes: [pass({})] })]).at(-1)).toEqual({
      key: 'unknown',
      label: 'Não informado',
      count: 1
    });
  });
});

describe('funil da recuperação', () => {
  it('mostra quantos candidatos seguem depois de cada etapa, com as contagens do rastro', () => {
    // Contagens de uma busca feita pelo aplicativo com o motor real: 27 + 0 - 0 - 1 = 10 + 16.
    const stages = funnelStages(
      round({
        candidates: { lexical: 27, symbol: 0, fused: 27, injected: 0 },
        dropped: { technology: 0, perFile: 1, beyondLimit: 16 },
        returned: 10
      })
    )!;

    expect(stages.map((stage) => stage.value)).toEqual([27, 0, 27, 27, 27, 26, 10]);
    expect(stages.map((stage) => stage.change)).toEqual([
      undefined,
      undefined,
      undefined,
      'entraram 0',
      'saíram 0',
      'saíram 1',
      'ficaram de fora 16'
    ]);
    expect(stages.slice(0, 2).map((stage) => stage.tone)).toEqual(['lexical', 'symbol']);
    expect(funnelSummary(stages)).toContain('devolvidos, dentro do limite: 10');
    expect(funnelSummary(stages)).toContain('tabela abaixo');
  });

  it('o registro do motor fecha a conta', () => {
    expect(funnelStages(trace.rounds[0]!)?.at(-1)?.value).toBe(trace.rounds[0]!.returned);
  });

  it('não desenha quando as contagens não fecham entre si', () => {
    expect(
      funnelStages(
        round({
          candidates: { lexical: 5, symbol: 0, fused: 5, injected: 0 },
          dropped: { technology: 0, perFile: 0, beyondLimit: 0 },
          returned: 3
        })
      )
    ).toBeNull();
    expect(
      funnelStages(
        round({
          candidates: { lexical: 1, symbol: 0, fused: 1, injected: 0 },
          dropped: { technology: 0, perFile: 4, beyondLimit: 0 },
          returned: 0
        })
      )
    ).toBeNull();
  });
});

describe('curva de notas', () => {
  const scores = [0.03, 0.02, 0.016, 0.015, 0.014, 0.01];
  const single = (over: Partial<SearchTrace> = {}): SearchTrace => ({
    ...trace,
    rounds: [round({ dropped: { technology: 0, perFile: 1, beyondLimit: 2 }, returned: 3 })],
    candidateScores: scores,
    ...over
  });

  it('o corte é onde a seleção fechou: devolvidos mais os que o teto por arquivo tirou, não o limite pedido', () => {
    const curve = scoreCurve(single());

    expect(curve).toEqual({ scores, examined: 4, returned: 3, perFile: 1 });
    expect(curveSummary(curve)).toContain('O limite fechou na 4ª posição: 3 devolvidos, 1 fora pelo teto por arquivo');
    expect(curveSummary(curve)).toContain('Vai de 0,030000 na 1ª posição a 0,010000 na 6ª');
  });

  it('com duas rodadas, vale a seleção da fusão entre elas', () => {
    const merged = single({
      rounds: [round({}), round({ kind: 'names' })],
      merge: { candidates: 6, dropped: { perFile: 2, beyondLimit: 3 } },
      results: [result({})]
    });

    expect(scoreCurve(merged)).toMatchObject({ examined: 3, returned: 1, perFile: 2 });
  });

  it('sem como saber onde o limite fechou, não marca corte nenhum', () => {
    expect(scoreCurve(single({ rounds: [round({}), round({ kind: 'names' })] })).examined).toBeNull();
    expect(scoreCurve(single({ candidateScores: [0.03, 0.02] })).examined).toBeNull();
    expect(curveSummary(scoreCurve(single({ candidateScores: [0.03, 0.02] })))).not.toContain('O limite fechou');
  });
});

describe('séries por dia', () => {
  const days = [
    { day: '2026-12-02', executions: 5, noResult: 1, failed: 0, durationMs: { median: 4, p95: 9.5, samples: 5 } },
    { day: '2026-11-29', executions: 2, noResult: 2, failed: 0, durationMs: null },
    { day: '2026-11-30', executions: 3, noResult: 0, failed: 1, durationMs: { median: 3, p95: 12, samples: 2 } }
  ];

  it('o calendário é contínuo: dia sem registro entra com zero buscas e sem tempo', () => {
    const series = daySeries(days);

    expect(series.days).toEqual(['2026-11-29', '2026-11-30', '2026-12-01', '2026-12-02']);
    expect(series.executions).toEqual([2, 3, 0, 5]);
    expect(series.noResult).toEqual([2, 0, 0, 1]);
    expect(series.median).toEqual([null, 3, null, 4]);
    expect(series.p95).toEqual([null, 12, null, 9.5]);
    expect(measuredDays(series)).toBe(2);
  });

  it('os resumos dizem o período, os totais e onde está a tabela, sem percentual', () => {
    const series = daySeries(days);

    expect(volumeSummary(series)).toBe(
      'Buscas por dia, de 29/11/2026 a 02/12/2026: 10 buscas, 3 sem resultado. Os números estão na tabela "Por dia", abaixo.'
    );
    expect(durationSummary(series)).toContain('a mediana do dia foi de 3 ms a 4 ms');
    expect(durationSummary(series)).toContain('o percentil 95, de 9,5 ms a 12 ms');
  });

  it('sem dia nenhum, não há série', () => {
    expect(daySeries([]).days).toEqual([]);
  });
});

describe('cores das séries', () => {
  const tokens = readFileSync(resolve(process.cwd(), 'src/shared/styles/_tokens.scss'), 'utf8');
  const surface = /--charcoal-900:\s*(#[0-9a-f]{6})/i.exec(tokens)![1]!;

  const luminance = (hex: string): number => {
    const channel = (at: number) => {
      const value = parseInt(hex.slice(at, at + 2), 16) / 255;
      return value <= 0.03928 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4;
    };
    return 0.2126 * channel(1) + 0.7152 * channel(3) + 0.0722 * channel(5);
  };
  const contrast = (a: string, b: string): number => {
    const [high, low] = [luminance(a), luminance(b)].sort((x, y) => y - x) as [number, number];
    return (high + 0.05) / (low + 0.05);
  };

  it('a superfície dos gráficos é a que os tokens dão a --color-surface', () => {
    expect(tokens).toMatch(/--color-surface:\s*var\(--charcoal-900\)/);
  });

  it.each(Object.entries(CHART_COLOR))('%s tem contraste de 3:1 ou mais contra a superfície', (_, color) => {
    expect(contrast(color, surface)).toBeGreaterThanOrEqual(3);
  });

  it('nenhuma cor se repete', () => {
    expect(new Set(Object.values(CHART_COLOR)).size).toBe(Object.keys(CHART_COLOR).length);
  });
});
