import engineeringRevisions from '@contracts/fixtures/engineering/revisions.json';
import engineeringSeries from '@contracts/fixtures/engineering/knowledge-series.json';
import { describe, expect, it } from 'vitest';

import { harnessRevisionsSchema, knowledgeSeriesSchema, type KnowledgeSeries } from '@/shared/schema';

import {
  buildEvolution,
  coverageNotes,
  MAX_AXIS_MONTHS,
  MAX_MODULES,
  milestonesOf,
  monthLabel,
  monthOf,
  monthsBetween,
  WHOLE_PERIOD,
  withFrom,
  withTo,
  type EvolutionInput,
  type Milestone
} from '../../../domain/brain/brain-series';
import { decisions, registry, shared } from '../../support/brain-test-data';

const series: KnowledgeSeries = knowledgeSeriesSchema.parse(engineeringSeries);
const revisions = harnessRevisionsSchema.parse(engineeringRevisions);

const input = (overrides: Partial<EvolutionInput> = {}): EvolutionInput => ({
  series,
  milestones: [],
  period: WHOLE_PERIOD,
  moduleAllowed: null,
  categoryAllowed: null,
  labelOf: (id) => id,
  ...overrides
});

const withSeries = (overrides: Partial<KnowledgeSeries>): KnowledgeSeries => ({ ...series, ...overrides });

describe('meses', () => {
  it('o mês de uma data é o do instante em UTC, como o dos commits', () => {
    expect(monthOf('2026-11-30T23:30:00-03:00')).toBe('2026-12');
    expect(monthOf('2026-01-05T00:00:00Z')).toBe('2026-01');
    expect(monthOf(null)).toBeNull();
    expect(monthOf('não é data')).toBeNull();
  });

  it('o eixo é contínuo e atravessa a virada do ano', () => {
    expect(monthsBetween('2025-11', '2026-02')).toEqual(['2025-11', '2025-12', '2026-01', '2026-02']);
    expect(monthsBetween('2026-03', '2026-03')).toEqual(['2026-03']);
    expect(monthsBetween('2026-03', '2026-01')).toEqual([]);
    expect(monthsBetween('2026-13', '2027-01')).toEqual([]);
  });

  it('a escala escreve o mês por extenso curto', () => {
    expect(monthLabel('2026-12')).toBe('dez/2026');
  });
});

describe('o eixo e os commits', () => {
  it('o mês sem commit aparece com zero e não some do eixo', () => {
    const evolution = buildEvolution(input());
    expect(evolution.axis).toEqual(['2026-01', '2026-02', '2026-03']);
    expect(evolution.rows.map((row) => row.commits)).toEqual([2, 0, 4]);
  });

  it('a soma dos meses é a dos commits da série', () => {
    expect(buildEvolution(input()).commitsInPeriod).toBe(series.commits);
  });

  it('cada módulo tem um valor por mês do eixo, e a soma é o total dele', () => {
    const { modules } = buildEvolution(input());
    const legado = modules.find((module) => module.id === 'legado');
    expect(legado?.months).toEqual([1, 0, 1]);
    for (const module of modules) expect(module.months.reduce((a, b) => a + b, 0)).toBe(module.total);
  });

  it('empate no ranking desempata pelo nome, não pela ordem do motor', () => {
    const { modules } = buildEvolution(input());
    // legado, src/Loja e web/src têm 2 commits; tests tem 1.
    expect(modules.map((module) => module.id)).toEqual(['legado', 'src/Loja', 'web/src', 'tests']);
    const reversed = buildEvolution(input({ series: withSeries({ modules: [...series.modules].reverse() }) }));
    expect(reversed.modules.map((module) => module.id)).toEqual(['legado', 'src/Loja', 'web/src', 'tests']);
  });

  it('o nome que desempata é o que a pessoa lê, não o id', () => {
    const { modules } = buildEvolution(input({ labelOf: (id) => (id === 'web/src' ? 'Aaa' : id) }));
    expect(modules[0]?.id).toBe('web/src');
  });

  it('a lista traz até doze módulos e diz quantos ficaram além', () => {
    const many = Array.from({ length: MAX_MODULES + 3 }, (_, n) => ({
      id: `m${String(n).padStart(2, '0')}`,
      total: 1,
      months: [{ month: '2026-02', commits: 1 }]
    }));
    const evolution = buildEvolution(input({ series: withSeries({ modules: many }) }));
    expect(evolution.modules).toHaveLength(MAX_MODULES);
    expect(evolution.modulesBeyond).toBe(3);
  });

  it('módulo que os filtros escondem fica fora da lista', () => {
    const { modules } = buildEvolution(input({ moduleAllowed: (id) => id !== 'legado' }));
    expect(modules.map((module) => module.id)).not.toContain('legado');
  });

  it('um eixo grande demais fica com os meses mais recentes e conta os marcos que ficaram de fora', () => {
    const early: Milestone = { kind: 'decision', month: '2001-01' };
    const evolution = buildEvolution(input({ milestones: [early, { kind: 'decision', month: '2026-03' }] }));
    expect(evolution.axis).toHaveLength(MAX_AXIS_MONTHS);
    expect(evolution.axis.at(-1)).toBe('2026-03');
    expect(evolution.milestonesOutside).toBe(1);
  });
});

describe('o período', () => {
  it('recorta o eixo, os commits e o ranking, e deixa o total do que está fora', () => {
    const evolution = buildEvolution(input({ period: { from: '2026-03', to: null } }));
    expect(evolution.axis).toEqual(['2026-03']);
    expect(evolution.commitsInPeriod).toBe(4);
    expect(evolution.modules.map((module) => module.id)).toEqual(['legado', 'web/src']);
    expect(evolution.span).toEqual(['2026-01', '2026-02', '2026-03']);
  });

  it('módulo sem commit no período sai da lista', () => {
    const evolution = buildEvolution(input({ period: { from: '2026-02', to: '2026-02' } }));
    expect(evolution.rows.map((row) => row.commits)).toEqual([0]);
    expect(evolution.modules).toEqual([]);
  });

  it('um período fora do eixo é ajustado a ele em vez de esvaziar tudo', () => {
    const evolution = buildEvolution(input({ period: { from: '2020-01', to: '2030-01' } }));
    expect(evolution.axis).toEqual(['2026-01', '2026-02', '2026-03']);
  });

  it('o início depois do fim puxa o outro lado junto', () => {
    expect(withFrom({ from: null, to: '2026-02' }, '2026-03')).toEqual({ from: '2026-03', to: '2026-03' });
    expect(withTo({ from: '2026-03', to: null }, '2026-01')).toEqual({ from: '2026-01', to: '2026-01' });
    expect(withFrom({ from: '2026-01', to: '2026-03' }, null)).toEqual({ from: null, to: '2026-03' });
  });
});

describe('os marcos', () => {
  const found = milestonesOf({ registry, shared, decisions, revisions });

  it('só o conhecimento aprovado vale, e a biblioteca só enquanto não foi retirada', () => {
    const kinds = found.reduce<Record<string, number>>(
      (all, item) => ({ ...all, [item.kind]: (all[item.kind] ?? 0) + 1 }),
      {}
    );
    expect(kinds).toEqual({ knowledge: 4, decision: 1, shared: 1, harness: 3 });
    expect(found.every((item) => item.month === '2026-11')).toBe(true);
  });

  it('marco sem data ou com data inválida não entra', () => {
    const none = milestonesOf({
      registry: registry.map((entry) => ({ ...entry, decidedAt: null })),
      shared: shared.map((entry) => ({ ...entry, promotedAt: 'ontem' })),
      decisions: [],
      revisions: null
    });
    expect(none).toEqual([]);
  });

  it('sem a série, os marcos aparecem sozinhos no eixo deles', () => {
    const evolution = buildEvolution(input({ series: null, milestones: found }));
    expect(evolution.axis).toEqual(['2026-11']);
    expect(evolution.hasCommits).toBe(false);
    expect(evolution.milestoneTotals).toEqual({ knowledge: 4, decision: 1, shared: 1, harness: 3 });
    expect(evolution.modules).toEqual([]);
  });

  it('com índice desligado a série não conta, e os marcos seguem', () => {
    const evolution = buildEvolution(
      input({
        series: withSeries({ state: 'unavailable', commits: 0, from: null, to: null, project: [], modules: [] }),
        milestones: found
      })
    );
    expect(evolution.axis).toEqual(['2026-11']);
  });

  it('os marcos dividem o eixo com os commits, cada um no seu mês', () => {
    const evolution = buildEvolution(
      input({
        milestones: [
          { kind: 'decision', month: '2026-02' },
          { kind: 'harness', month: '2026-03' }
        ]
      })
    );
    expect(evolution.rows.map((row) => row.milestones.decision)).toEqual([0, 1, 0]);
    expect(evolution.rows.map((row) => row.milestones.harness)).toEqual([0, 0, 1]);
  });

  it('um marco depois da série estende o eixo com meses sem commit', () => {
    const evolution = buildEvolution(input({ milestones: [{ kind: 'decision', month: '2026-05' }] }));
    expect(evolution.axis.at(-1)).toBe('2026-05');
    expect(evolution.rows.at(-1)?.commits).toBe(0);
  });

  it('o filtro de categoria vale para os marcos', () => {
    const evolution = buildEvolution(
      input({ milestones: found, categoryAllowed: (category) => category === 'decision' })
    );
    expect(evolution.milestoneTotals).toEqual({ knowledge: 0, decision: 1, shared: 0, harness: 0 });
  });
});

describe('o aviso de cobertura', () => {
  it('diz de que mês a que mês vai a série', () => {
    expect(coverageNotes(series)).toEqual(['A série vai de 2026-01 a 2026-03.']);
  });

  it('com exatamente 1.000 commits, avisa que pode haver commits mais antigos', () => {
    const notes = coverageNotes(withSeries({ atCeiling: true }));
    expect(notes).toContain(
      'O índice guarda os 1.000 commits mais recentes; pode haver commits mais antigos que ele não tem.'
    );
  });

  it('diz o que ficou sem data e os módulos que não couberam', () => {
    const notes = coverageNotes(withSeries({ undated: 2, modulesCut: 3 }));
    expect(notes.join(' ')).toContain('2 commits sem data ficaram fora da série');
    expect(notes.join(' ')).toContain('3 módulos com menos commits não estão na lista');
  });

  it('sem índice, sem inteligência local ou sem leitura, diz que só os marcos aparecem', () => {
    expect(coverageNotes(null)[0]).toContain('só os marcos aparecem');
    expect(coverageNotes(withSeries({ state: 'unavailable' }))[0]).toContain('não está ligada');
    expect(coverageNotes(withSeries({ state: 'notIndexed' }))[0]).toContain('ainda não tem índice');
  });

  it('um índice só com commits sem data não finge uma série', () => {
    const notes = coverageNotes(withSeries({ commits: 0, from: null, to: null, undated: 4 }));
    expect(notes).toEqual(['O índice tem 4 commits sem data: nenhum entra na série.']);
  });
});
