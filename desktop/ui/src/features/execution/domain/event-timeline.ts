import { describeEvent, type TimelineEvent } from './run-timeline';
import { parseInstant } from './event-time';

/** Um evento que a tela mostra. `instant` só existe quando o motor registrou um `at` legível. */
export type TimelineLine = {
  seq: number;
  type: string;
  text: string;
  at: string | null;
  instant: number | null;
};

/** `gapMs` é o tempo desde o evento mostrado logo antes; `null` quando não há dois instantes reais para subtrair. */
export type TimelineEntry =
  | { kind: 'line'; key: number; text: string; at: string | null; gapMs: number | null }
  | { kind: 'group'; key: number; text: string; at: string | null; gapMs: number | null; lines: TimelineEntryLine[] };

export type TimelineEntryLine = { seq: number; text: string; at: string | null; gapMs: number | null };

/**
 * `timed`: todos os eventos mostrados têm hora. `partial`: só alguns têm, e a tela volta à ordem simples. `none`:
 * nenhum tem (motor ou histórico antigo).
 */
export type TimelineClock = 'timed' | 'partial' | 'none';

export type EventTimeline = { entries: TimelineEntry[]; clock: TimelineClock; count: number };

/** Eventos repetitivos que viram um item só quando vêm em sequência: tipo do evento, texto do grupo. */
const GROUPS: Record<string, (count: number) => string> = {
  'context.retrieved': (count) => `${count} trechos recuperados`
};

/** Os eventos que a pessoa vê, na ordem do motor, sem os internos. */
export function timelineLines(events: readonly TimelineEvent[]): TimelineLine[] {
  return events.flatMap((event) => {
    const text = describeEvent(event);
    if (!text) return [];
    const instant = parseInstant(event.at);
    return [{ seq: event.seq, type: event.type, text, at: instant === null ? null : (event.at ?? null), instant }];
  });
}

function clockOf(lines: readonly TimelineLine[]): TimelineClock {
  const timed = lines.filter((line) => line.instant !== null).length;
  if (timed === 0) return 'none';
  return timed === lines.length ? 'timed' : 'partial';
}

function gapBetween(previous: TimelineLine | undefined, line: TimelineLine): number | null {
  if (!previous || previous.instant === null || line.instant === null) return null;
  const gap = line.instant - previous.instant;
  return gap >= 0 ? gap : null;
}

export function buildEventTimeline(events: readonly TimelineEvent[]): EventTimeline {
  const lines = timelineLines(events);
  const clock = clockOf(lines);
  const timed = clock === 'timed';
  const shown = lines.map((line, index): TimelineEntryLine => ({
    seq: line.seq,
    text: line.text,
    at: timed ? line.at : null,
    gapMs: timed ? gapBetween(lines[index - 1], line) : null
  }));

  const entries: TimelineEntry[] = [];
  let index = 0;
  while (index < lines.length) {
    const type = lines[index]!.type;
    let end = index + 1;
    while (end < lines.length && lines[end]!.type === type) end += 1;
    const run = shown.slice(index, end);
    const groupText = GROUPS[type];
    if (groupText && run.length > 1) {
      const first = run[0]!;
      entries.push({
        kind: 'group',
        key: first.seq,
        text: groupText(run.length),
        at: first.at,
        gapMs: first.gapMs,
        lines: run
      });
    } else {
      for (const line of run)
        entries.push({ kind: 'line', key: line.seq, text: line.text, at: line.at, gapMs: line.gapMs });
    }
    index = end;
  }
  return { entries, clock, count: lines.length };
}
