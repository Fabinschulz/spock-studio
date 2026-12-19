import { describe, expect, it } from 'vitest';

import { buildEventTimeline } from '../../domain/event-timeline';
import type { TimelineEvent } from '../../domain/run-timeline';

const at = (seconds: number, ms = 0) => new Date(Date.UTC(2026, 11, 18, 14, 0, seconds, ms)).toISOString();

function ev(seq: number, type: string, when?: string, data: Record<string, unknown> = {}): TimelineEvent {
  return { seq, type, data, ...(when ? { at: when } : {}) };
}

const chunk = (seq: number, path: string, when?: string) => ev(seq, 'context.retrieved', when, { filePath: path });

describe('buildEventTimeline', () => {
  it('com hora em todos os eventos, calcula a duração só entre horas reais', () => {
    const timeline = buildEventTimeline([
      ev(0, 'workflow.started', at(0)),
      ev(1, 'agent.started', at(2, 400), { agentId: 'architecture' }),
      ev(2, 'agent.completed', at(74, 400), { agentId: 'architecture' })
    ]);

    expect(timeline.clock).toBe('timed');
    expect(timeline.entries.map((entry) => [entry.text, entry.at !== null, entry.gapMs])).toEqual([
      ['Execução iniciada', true, null],
      ['Arquitetura começou', true, 2400],
      ['Arquitetura concluiu', true, 72_000]
    ]);
  });

  it('não conta os eventos internos nem usa a hora deles', () => {
    const timeline = buildEventTimeline([
      ev(0, 'workflow.started', at(0)),
      ev(1, 'run.state', at(30), { state: 'running' }),
      ev(2, 'workflow.completed', at(31))
    ]);

    expect(timeline.count).toBe(2);
    expect(timeline.entries.map((entry) => entry.gapMs)).toEqual([null, 31_000]);
  });

  it('agrupa trechos recuperados em sequência sem perder nenhum texto', () => {
    const timeline = buildEventTimeline([
      ev(0, 'workflow.started', at(0)),
      chunk(1, 'a.md', at(1)),
      chunk(2, 'b.md', at(2)),
      chunk(3, 'c.md', at(4)),
      ev(4, 'agent.started', at(5), { agentId: 'architecture' })
    ]);

    expect(timeline.count).toBe(5);
    expect(timeline.entries).toHaveLength(3);
    const group = timeline.entries[1]!;
    expect(group).toMatchObject({ kind: 'group', text: '3 trechos recuperados', gapMs: 1000 });
    expect(group.kind === 'group' && group.lines.map((line) => [line.text, line.gapMs])).toEqual([
      ['Trecho recuperado de a.md', 1000],
      ['Trecho recuperado de b.md', 1000],
      ['Trecho recuperado de c.md', 2000]
    ]);
    expect(timeline.entries[2]).toMatchObject({ text: 'Arquitetura começou', gapMs: 1000 });
  });

  it('um trecho sozinho continua sendo um evento comum; trechos separados formam grupos separados', () => {
    const timeline = buildEventTimeline([
      chunk(0, 'a.md'),
      ev(1, 'agent.started', undefined, { agentId: 'architecture' }),
      chunk(2, 'b.md'),
      chunk(3, 'c.md')
    ]);

    expect(timeline.entries.map((entry) => [entry.kind, entry.text])).toEqual([
      ['line', 'Trecho recuperado de a.md'],
      ['line', 'Arquitetura começou'],
      ['group', '2 trechos recuperados']
    ]);
  });

  it('agrupa mesmo sem hora, mantendo a ordem do motor', () => {
    const timeline = buildEventTimeline([chunk(1, 'a.md'), chunk(2, 'b.md')]);

    expect(timeline.clock).toBe('none');
    expect(timeline.entries).toEqual([
      {
        kind: 'group',
        key: 1,
        text: '2 trechos recuperados',
        at: null,
        gapMs: null,
        lines: [
          { seq: 1, text: 'Trecho recuperado de a.md', at: null, gapMs: null },
          { seq: 2, text: 'Trecho recuperado de b.md', at: null, gapMs: null }
        ]
      }
    ]);
  });

  it('sem hora nenhuma, não inventa hora nem duração', () => {
    const timeline = buildEventTimeline([ev(0, 'workflow.started'), ev(1, 'workflow.completed')]);

    expect(timeline.clock).toBe('none');
    expect(timeline.entries.every((entry) => entry.at === null && entry.gapMs === null)).toBe(true);
  });

  it('com hora só em parte dos eventos, volta à ordem simples', () => {
    const timeline = buildEventTimeline([
      ev(0, 'workflow.started', at(0)),
      ev(1, 'agent.started', undefined, { agentId: 'architecture' }),
      ev(2, 'workflow.completed', at(9))
    ]);

    expect(timeline.clock).toBe('partial');
    expect(timeline.entries.every((entry) => entry.at === null && entry.gapMs === null)).toBe(true);
  });

  it('trata hora ilegível como ausente', () => {
    const timeline = buildEventTimeline([ev(0, 'workflow.started', 'ontem'), ev(1, 'workflow.completed', 'amanhã')]);

    expect(timeline.clock).toBe('none');
  });

  it('esconde a duração quando o relógio anda para trás', () => {
    const timeline = buildEventTimeline([ev(0, 'workflow.started', at(10)), ev(1, 'workflow.completed', at(5))]);

    expect(timeline.clock).toBe('timed');
    expect(timeline.entries.map((entry) => entry.gapMs)).toEqual([null, null]);
  });

  it('sem eventos visíveis, não há o que mostrar', () => {
    expect(buildEventTimeline([ev(0, 'run.state')])).toEqual({ entries: [], clock: 'none', count: 0 });
  });
});
