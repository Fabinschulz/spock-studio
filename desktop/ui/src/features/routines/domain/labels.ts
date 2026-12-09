import type { Routine, RunItem } from '@/shared/schema';
import { runStateLabel } from '@/shared/utils';
import type { Tone } from '@mariliz/ui-kit';

import type { RoutineDraftInput } from '../service/routine-api';

type Trigger = NonNullable<RoutineDraftInput['trigger']>;
type EventKind = NonNullable<RoutineDraftInput['eventKind']>;
type Translate = (key: string, vars?: Record<string, string>) => string;

export function triggerLabel(
  routine: Pick<Routine, 'trigger' | 'intervalHours' | 'eventKind'>,
  t: Translate
): string {
  if (routine.trigger === 'interval') {
    return t('routines.triggerIntervalShort', { hours: String(routine.intervalHours ?? '?') });
  }
  if (routine.trigger === 'event') {
    return eventKindLabel(routine.eventKind, t);
  }
  return t('routines.triggerManualShort');
}

export function eventKindLabel(kind: EventKind | null | undefined, t: Translate): string {
  switch (kind) {
    case 'sync.finished':
      return t('routines.eventSync');
    case 'iac.drift.found':
      return t('routines.eventDrift');
    case 'run.failed':
      return t('routines.eventRunFailed');
    case 'run.completed':
      return t('routines.eventRunCompleted');
    default:
      return t('routines.triggerEventShort');
  }
}

export function triggerDescription(trigger: Trigger, t: Translate): string {
  switch (trigger) {
    case 'interval':
      return t('routines.triggerIntervalHint');
    case 'event':
      return t('routines.triggerEventHint');
    default:
      return t('routines.triggerManualHint');
  }
}

/** Origem da execução de rotina: o detalhe do evento, o tipo de gatilho, ou manual. */
export function runOriginLabel(run: Pick<RunItem, 'trigger' | 'triggerDetail'>, t: Translate): string {
  if (run.triggerDetail) {
    if (run.triggerDetail === 'sync.finished') return t('routines.eventSync');
    if (run.triggerDetail === 'iac.drift.found') return t('routines.eventDrift');
    if (run.triggerDetail === 'run.failed') return t('routines.eventRunFailed');
    if (run.triggerDetail === 'run.completed') return t('routines.eventRunCompleted');
    return run.triggerDetail;
  }
  if (run.trigger === 'interval') return t('routines.triggerIntervalShort', { hours: '—' });
  if (run.trigger === 'event') return t('routines.triggerEventShort');
  return t('routines.triggerManualShort');
}

export function runStateTone(run: Pick<RunItem, 'state' | 'interrupted'>): Tone {
  if (run.interrupted) return 'warning';
  switch (run.state) {
    case 'completed':
      return 'success';
    case 'completed_with_limitations':
    case 'requires_intervention':
      return 'warning';
    case 'failed':
      return 'danger';
    case 'running':
    case 'validating':
    case 'awaiting_approval':
      return 'info';
    default:
      return 'neutral';
  }
}

export function displayRunState(run: Pick<RunItem, 'state' | 'interrupted'>): string {
  return run.interrupted ? 'Interrompida' : runStateLabel(run.state);
}
