import { formatClock, formatDuration, formatInstant, parseInstant } from '../../domain/event-time';
import type {
  EventTimeline as EventTimelineModel,
  TimelineEntry,
  TimelineEntryLine
} from '../../domain/event-timeline';
import styles from './event-timeline.module.scss';

type Moment = { at: string | null; gapMs: number | null };

function Moments({ at, gapMs, timeZone }: Moment & { timeZone?: string }) {
  const instant = parseInstant(at);
  if (at === null || instant === null) return null;
  return (
    <span className={styles.moments}>
      <time className={styles.time} dateTime={at} title={formatInstant(instant, timeZone)}>
        {formatClock(instant, timeZone)}
      </time>
      {gapMs !== null ? (
        <span className={styles.gap} title={`${formatDuration(gapMs)} depois do evento anterior`}>
          +{formatDuration(gapMs)}
        </span>
      ) : null}
    </span>
  );
}

function Line({ line, timeZone }: { line: TimelineEntryLine; timeZone?: string }) {
  return (
    <li className={styles.line}>
      <Moments at={line.at} gapMs={line.gapMs} timeZone={timeZone} />
      <span className={styles.text}>{line.text}</span>
    </li>
  );
}

function Entry({ entry, timeZone }: { entry: TimelineEntry; timeZone?: string }) {
  if (entry.kind === 'line') {
    return (
      <li className={styles.row}>
        <Moments at={entry.at} gapMs={entry.gapMs} timeZone={timeZone} />
        <span className={styles.text}>{entry.text}</span>
      </li>
    );
  }
  return (
    <li className={styles.row}>
      <Moments at={entry.at} gapMs={entry.gapMs} timeZone={timeZone} />
      <details className={styles.group}>
        <summary className={styles.summary}>{entry.text}</summary>
        <ol className={styles.nested} aria-label={entry.text}>
          {entry.lines.map((line) => (
            <Line key={line.seq} line={line} timeZone={timeZone} />
          ))}
        </ol>
      </details>
    </li>
  );
}

/**
 * A linha do tempo da execução. Hora e duração só aparecem quando todos os eventos mostrados trazem a hora do motor;
 * sem ela, ou com ela só em parte, a ordem é a única informação e a tela não preenche o que falta.
 */
export function EventTimeline({ timeline, timeZone }: { timeline: EventTimelineModel; timeZone?: string }) {
  return (
    <>
      <ol className={styles.list} aria-label="O que aconteceu" aria-live="polite">
        {timeline.entries.map((entry) => (
          <Entry key={entry.key} entry={entry} timeZone={timeZone} />
        ))}
      </ol>
      {timeline.clock === 'none' ? (
        <p className={styles.note}>Este histórico não registrou a hora dos eventos.</p>
      ) : null}
    </>
  );
}
