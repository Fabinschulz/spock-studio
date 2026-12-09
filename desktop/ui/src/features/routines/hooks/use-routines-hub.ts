import type { EngineClient } from '@/shared/api';
import { useAction, useAsyncResource } from '@/shared/hooks';
import {
  runListSchema,
  type Routine,
  type RoutineStepOption,
  type RoutineTemplate,
  type RunItem
} from '@/shared/schema';
import { useCallback, useMemo, useState } from 'react';

import { emptyDraft, toDraft } from '../domain/draft';
import { computeRunStats, type RoutineRunStats } from '../domain/run-stats';
import {
  createRoutineApi,
  type RoutineApi,
  type RoutineDraftInput,
  type RoutineRunResult
} from '../service/routine-api';

export type RoutinesHub = {
  routines: Routine[];
  templates: RoutineTemplate[];
  steps: RoutineStepOption[];
  runs: RunItem[];
  stats: RoutineRunStats;
};

export type RoutinesTab = 'templates' | 'mine' | 'runs';

export function useRoutinesHub(client: EngineClient, projectId: string) {
  const api = useMemo(() => createRoutineApi(client), [client]);
  const load = useCallback(async (): Promise<RoutinesHub> => {
    const [routines, templates, steps, listed] = await Promise.all([
      api.list(projectId),
      api.templates(),
      api.stepCatalog(),
      client.request('run.list', { projectId, kinds: ['routine'], limit: 50 }, runListSchema)
    ]);
    return {
      routines,
      templates,
      steps,
      runs: listed.runs,
      stats: computeRunStats(listed.runs)
    };
  }, [api, client, projectId]);

  const hub = useAsyncResource(load, { keepPrevious: true });
  const action = useAction(hub.reload);
  const [draft, setDraft] = useState<RoutineDraftInput>(emptyDraft);
  const [tab, setTab] = useState<RoutinesTab>('templates');
  const [lastRun, setLastRun] = useState<RoutineRunResult | null>(null);
  const [removingId, setRemovingId] = useState<string | null>(null);

  return {
    api,
    hub,
    action,
    draft,
    setDraft,
    tab,
    setTab,
    lastRun,
    setLastRun,
    removingId,
    setRemovingId,
    resetDraft: () => setDraft(emptyDraft()),
    editRoutine: (routine: Routine) => {
      setDraft(toDraft(routine));
      setTab('mine');
    }
  };
}

export type RoutinesHubController = ReturnType<typeof useRoutinesHub>;
export type { RoutineApi, RoutineDraftInput, RoutineRunResult };
