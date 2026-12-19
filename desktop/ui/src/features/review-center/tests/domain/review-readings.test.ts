import { describe, expect, it } from 'vitest';

import type { ReviewItem, SourceState } from '../../domain/review-item';
import { glanceFromSources, reviewGlanceSummary } from '../../domain/review-readings';

const item = (partial: Partial<ReviewItem> & Pick<ReviewItem, 'id' | 'source'>): ReviewItem => ({
  projectId: 'p-1',
  projectName: 'Loja',
  title: partial.id,
  note: 'nota',
  since: null,
  href: '/',
  urgent: false,
  ...partial
});

const ready = (items: ReviewItem[]): SourceState => ({ status: 'ready', items });

describe('review-readings', () => {
  it('conta por origem e urgentes sem inventar saude', () => {
    const counts = glanceFromSources(
      {
        runs: ready([item({ id: 'r1', source: 'runs', urgent: true }), item({ id: 'r2', source: 'runs' })]),
        modernization: ready([item({ id: 'm1', source: 'modernization' })]),
        infrastructure: ready([])
      },
      true
    );
    expect(counts).toEqual({
      executions: 2,
      modernization: 1,
      infrastructure: 0,
      urgent: 1,
      failedSources: 0
    });
  });

  it('origem com erro vira Sem dado e conta falha', () => {
    const counts = glanceFromSources(
      {
        runs: ready([item({ id: 'r1', source: 'runs' })]),
        modernization: { status: 'error', message: 'falhou' },
        infrastructure: ready([])
      },
      true
    );
    expect(counts.executions).toBe(1);
    expect(counts.modernization).toBeNull();
    expect(counts.failedSources).toBe(1);
  });

  it('sem projeto nao conta modernizacao nem infraestrutura', () => {
    const counts = glanceFromSources(
      {
        runs: ready([item({ id: 'r1', source: 'runs' })]),
        modernization: ready([item({ id: 'm1', source: 'modernization' })]),
        infrastructure: ready([item({ id: 'i1', source: 'infrastructure' })])
      },
      false
    );
    expect(counts.modernization).toBeNull();
    expect(counts.infrastructure).toBeNull();
    expect(counts.executions).toBe(1);
  });

  it('resume em texto sem inventar portfolio saudavel', () => {
    expect(
      reviewGlanceSummary({ executions: 2, modernization: 1, infrastructure: 0, urgent: 1, failedSources: 0 }, true)
    ).toBe('2 em execucoes; 1 no plano; 0 em infraestrutura; 1 urgentes.');
  });
});
