import type { Routine } from '@/shared/schema';

import type { RoutineDraftInput } from '../service/routine-api';

export function emptyDraft(): RoutineDraftInput {
  return {
    name: '',
    description: '',
    enabled: true,
    trigger: 'manual',
    steps: []
  };
}

export function toDraft(routine: Routine): RoutineDraftInput {
  return {
    id: routine.id,
    name: routine.name,
    description: routine.description,
    enabled: routine.enabled,
    trigger: routine.trigger,
    intervalHours: routine.intervalHours ?? null,
    eventKind: routine.eventKind ?? null,
    steps: routine.steps.map((step) => ({
      id: step.id,
      capabilityId: step.capabilityId,
      input: step.input,
      onFailure: step.onFailure,
      retryLimit: step.retryLimit
    }))
  };
}

export function draftIsReady(draft: RoutineDraftInput): boolean {
  return draft.name.trim().length > 0 && draft.steps.length > 0;
}
