import reviewFixture from '@contracts/fixtures/golden/quality-review.json';
import { describe, expect, it } from 'vitest';

import { reviewResponseSchema, type Review, type ReviewFinding, type ReviewSummary } from '@/shared/schema';

import {
  categoryCounts,
  change,
  checkTotals,
  dimensions,
  evolution,
  formatReviewDuration,
  gatesDurationMs,
  historyWith,
  isOpen,
  previousComparable,
  priorityFindings,
  problemCount,
  reviewChecks,
  reviewDurationMs,
  severityCounts,
  trendOf
} from '../../domain/review-metrics';

const view = reviewResponseSchema.parse(reviewFixture);
const review: Review = view.review;

const gate = (id: string, state: NonNullable<Review['gates']>[number]['state'], durationMs = 1000) => ({
  id,
  kind: 'test',
  tool: 'npm',
  command: `npm run ${id}`,
  directory: '.',
  origin: 'package.json',
  state,
  exitCode: null,
  durationMs,
  summary: '',
  logTail: null
});

const summary = (over: Partial<ReviewSummary> & { id: string; createdAt: string }): ReviewSummary => ({
  mode: 'working_tree',
  branch: null,
  base: null,
  head: null,
  verdict: 'rejected',
  summary: '',
  counts: { files: 1, filesAnalyzed: 1, findings: 2, confirmed: 1, needsCheck: 1, recommendations: 0, bySeverity: {} },
  ...over
});

describe('verificações da revisão', () => {
  it('conta os juízes, menos o da entrega, e traduz o veredito de cada um', () => {
    const checks = reviewChecks(review);

    expect(checks.some((check) => check.id === 'final-delivery')).toBe(false);
    expect(checks).toHaveLength(review.judges.length - 1);
    expect(checks.find((check) => check.id === 'security')?.status).toBe('failed');
    expect(checks.find((check) => check.id === 'architecture')?.status).toBe('not_run');
  });

  it('inclui as verificações do projeto e só conta como aprovada a que passou', () => {
    const withGates: Review = {
      ...review,
      gates: [
        gate('build', 'passed'),
        gate('test', 'failed'),
        gate('lint', 'blocked'),
        gate('e2e', 'timed_out'),
        gate('docs', 'not_run'),
        gate('perf', 'cancelled')
      ]
    };

    const gates = reviewChecks(withGates).filter((check) => check.source === 'gate');

    expect(gates.map((check) => check.status)).toEqual([
      'approved',
      'failed',
      'inconclusive',
      'inconclusive',
      'not_run',
      'not_run'
    ]);
  });

  it('o que não rodou entra no total e nunca na taxa de aprovação', () => {
    const totals = checkTotals(reviewChecks(review));

    // Fixture: 1 reprovada, 2 com ressalvas, 5 não executadas.
    expect(totals).toMatchObject({ total: 8, approved: 0, approvedWithWarnings: 2, failed: 1, notRun: 5 });
    expect(totals.approvalRate).toBeCloseTo(2 / 8);
    expect(totals.completionRate).toBeCloseTo(3 / 8);
  });

  it('sem nenhuma verificação não há taxa, em vez de zero ou cem por cento', () => {
    const totals = checkTotals([]);

    expect(totals.total).toBe(0);
    expect(totals.approvalRate).toBeNull();
    expect(totals.completionRate).toBeNull();
  });

  it('inconclusiva não é concluída nem aprovada', () => {
    const totals = checkTotals([
      { id: 'a', label: 'a', source: 'judge', status: 'inconclusive' },
      { id: 'b', label: 'b', source: 'judge', status: 'approved' }
    ]);

    expect(totals.approvalRate).toBe(0.5);
    expect(totals.completionRate).toBe(0.5);
    expect(totals.inconclusive).toBe(1);
  });
});

describe('achados', () => {
  it('conta as cinco gravidades na ordem, inclusive as zeradas', () => {
    expect(severityCounts(review.findings)).toEqual([
      { severity: 'critical', count: 1 },
      { severity: 'high', count: 0 },
      { severity: 'medium', count: 2 },
      { severity: 'low', count: 0 },
      { severity: 'informational', count: 0 }
    ]);
  });

  it('agrupa por categoria, da mais cheia para a mais vazia, com o nome em português', () => {
    expect(categoryCounts(review.findings)).toEqual([
      { category: 'reliability', label: 'Confiabilidade', count: 2 },
      { category: 'security', label: 'Segurança', count: 1 }
    ]);
  });

  it('mantém o nome de uma categoria que a tela não conhece', () => {
    const extra = { ...review.findings[0]!, category: 'nova-categoria' } as ReviewFinding;

    expect(categoryCounts([extra])[0]?.label).toBe('nova-categoria');
  });

  it('descartar e aceitar o risco resolvem o achado; confirmar e pedir correção, não', () => {
    const finding = review.findings[0]!;
    const decided = (decision: 'confirmed' | 'dismissed_false_positive' | 'accepted_risk' | 'fix_requested') => [
      { findingId: finding.id, decision, justification: null, decidedAt: review.createdAt, reviewId: review.id }
    ];

    expect(isOpen(finding, [])).toBe(true);
    expect(isOpen(finding, decided('confirmed'))).toBe(true);
    expect(isOpen(finding, decided('fix_requested'))).toBe(true);
    expect(isOpen(finding, decided('dismissed_false_positive'))).toBe(false);
    expect(isOpen(finding, decided('accepted_risk'))).toBe(false);
  });

  it('os prioritários vêm do que bloqueia e da maior gravidade, e saem os já resolvidos', () => {
    const [blocking] = priorityFindings(view, 3);
    expect(blocking?.ruleId).toBe('QR-SEC-001');

    const resolved = {
      ...view,
      decisions: [
        {
          findingId: blocking!.id,
          decision: 'accepted_risk' as const,
          justification: 'conhecido',
          decidedAt: review.createdAt,
          reviewId: review.id
        }
      ]
    };
    expect(priorityFindings(resolved, 3).map((finding) => finding.ruleId)).not.toContain('QR-SEC-001');
    expect(priorityFindings(view, 1)).toHaveLength(1);
  });

  it('problemas são os confirmados mais os a conferir, sem as recomendações', () => {
    expect(problemCount({ confirmed: 2, needsCheck: 3 })).toBe(5);
  });
});

describe('dimensões', () => {
  it('uma por juiz, sem o da entrega, com o veredito e os números dele', () => {
    const list = dimensions(review);

    expect(list.map((item) => item.id)).not.toContain('final-delivery');
    expect(list.find((item) => item.id === 'security')).toMatchObject({ verdict: 'rejected' });
    expect(list.find((item) => item.id === 'security')?.findingIds).toHaveLength(1);
    expect(list.every((item) => item.progress === null)).toBe(true);
  });

  it('as verificações do projeto mostram quantos comandos passaram', () => {
    const withGates: Review = { ...review, gates: [gate('build', 'passed'), gate('test', 'failed')] };

    expect(dimensions(withGates).find((item) => item.id === 'execution')?.progress).toEqual({ done: 1, total: 2 });
  });
});

describe('tempo', () => {
  it('é do início ao fim da revisão e nulo se as datas não fecham', () => {
    expect(reviewDurationMs({ createdAt: '2026-11-10T12:00:00Z', finishedAt: '2026-11-10T12:00:42Z' })).toBe(42_000);
    expect(reviewDurationMs({ createdAt: '2026-11-10T12:00:42Z', finishedAt: '2026-11-10T12:00:00Z' })).toBeNull();
    expect(reviewDurationMs({ createdAt: 'x', finishedAt: 'y' })).toBeNull();
  });

  it.each([
    [400, 'menos de 1 s'],
    [42_000, '42 s'],
    [125_000, '2 min 05 s']
  ])('%i ms vira %s', (ms, text) => {
    expect(formatReviewDuration(ms)).toBe(text);
  });

  it('o tempo das verificações do projeto só existe quando elas rodaram', () => {
    expect(gatesDurationMs(review)).toBeNull();
    expect(gatesDurationMs({ ...review, gates: [gate('a', 'passed', 1500), gate('b', 'failed', 500)] })).toBe(2000);
  });
});

describe('comparação com revisões anteriores', () => {
  const current: Review = { ...review, id: 'atual', createdAt: '2026-11-10T12:00:00Z', mode: 'working_tree' };

  it('compara com a revisão comparável mais recente, e não com outra de outro tipo', () => {
    const history = [
      summary({ id: 'velha', createdAt: '2026-11-08T12:00:00Z' }),
      summary({ id: 'recente', createdAt: '2026-11-09T12:00:00Z' }),
      summary({ id: 'branch', createdAt: '2026-11-09T18:00:00Z', mode: 'branch', head: 'x', base: 'main' }),
      summary({ id: 'depois', createdAt: '2026-11-11T12:00:00Z' })
    ];

    expect(previousComparable(history, current)?.id).toBe('recente');
  });

  it('um commit não tem revisão comparável, e uma branch só se compara com a mesma contra a mesma base', () => {
    const commit: Review = { ...current, mode: 'commit' };
    const branch: Review = { ...current, mode: 'branch', head: 'feat/a', base: 'main' };
    const history = [
      summary({ id: 'c', createdAt: '2026-11-09T12:00:00Z', mode: 'commit' }),
      summary({ id: 'outra-base', createdAt: '2026-11-09T12:00:00Z', mode: 'branch', head: 'feat/a', base: 'develop' }),
      summary({ id: 'mesma', createdAt: '2026-11-08T12:00:00Z', mode: 'branch', head: 'feat/a', base: 'main' })
    ];

    expect(previousComparable(history, commit)).toBeNull();
    expect(previousComparable(history, branch)?.id).toBe('mesma');
  });

  it('sem histórico anterior não há comparação', () => {
    expect(previousComparable([], current)).toBeNull();
  });

  it('a revisão aberta entra no histórico se ele ainda não a trouxe', () => {
    const history = [summary({ id: 'a', createdAt: '2026-11-09T12:00:00Z' })];

    expect(historyWith(history, current).map((item) => item.id)).toEqual(['a', 'atual']);
    expect(historyWith([...history, current], current)).toHaveLength(2);
  });

  it('a variação diz o sentido e o tamanho', () => {
    expect(change(3, 5)).toEqual({ from: 3, to: 5, delta: 2, direction: 'up' });
    expect(change(5, 3).direction).toBe('down');
    expect(change(2, 2).direction).toBe('same');
  });

  it('a evolução pede ao menos duas revisões comparáveis e vem da mais antiga para a mais nova', () => {
    const one = [summary({ id: 'a', createdAt: '2026-11-09T12:00:00Z' })];
    expect(evolution(one, current)).toEqual([]);

    const points = evolution(
      [
        summary({ id: 'b', createdAt: '2026-11-10T12:00:00Z' }),
        summary({ id: 'a', createdAt: '2026-11-09T12:00:00Z' }),
        summary({ id: 'x', createdAt: '2026-11-09T13:00:00Z', mode: 'commit' })
      ],
      current
    );

    expect(points.map((point) => point.id)).toEqual(['a', 'b']);
    expect(points[0]).toMatchObject({ problems: 2, confirmed: 1, critical: 0 });
  });

  it('a tendência compara só as duas últimas: menos problemas melhora, mais piora', () => {
    const point = (problems: number) => ({
      id: String(problems),
      createdAt: '',
      verdict: 'rejected' as const,
      problems,
      confirmed: 0,
      critical: 0
    });

    expect(trendOf([point(5), point(2)])).toBe('improving');
    expect(trendOf([point(2), point(5)])).toBe('worsening');
    expect(trendOf([point(2), point(2)])).toBe('stable');
    expect(trendOf([point(2)])).toBeNull();
  });
});
