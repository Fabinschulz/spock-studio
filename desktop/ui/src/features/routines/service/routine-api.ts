import { engineRunSource, followRun, type EngineClient } from '@/shared/api';
import {
  routineDeletedSchema,
  routineGetSchema,
  routineListSchema,
  routineStepCatalogSchema,
  routineTemplatesSchema,
  runStartedSchema,
  snapshotOf,
  type Routine,
  type RoutineStepOption,
  type RoutineTemplate
} from '@/shared/schema';
import { z } from 'zod';

export type RoutineDraftInput = {
  id?: string;
  name: string;
  description?: string;
  enabled?: boolean;
  trigger?: 'manual' | 'interval' | 'event';
  intervalHours?: number | null;
  eventKind?: 'sync.finished' | 'iac.drift.found' | 'run.failed' | 'run.completed' | null;
  steps: Array<{
    id?: string;
    capabilityId: string;
    input?: Record<string, unknown>;
    onFailure?: 'stop' | 'continue' | 'retry';
    retryLimit?: number;
  }>;
};

/** Resultado real da execução: o id e o estado terminal do retrato. */
export type RoutineRunResult = {
  runId: string;
  state: string;
};

export interface RoutineApi {
  list(projectId: string): Promise<Routine[]>;
  get(projectId: string, routineId: string): Promise<Routine>;
  save(projectId: string, routine: RoutineDraftInput): Promise<Routine>;
  remove(projectId: string, routineId: string): Promise<void>;
  duplicate(projectId: string, routineId: string): Promise<Routine>;
  setEnabled(projectId: string, routineId: string, enabled: boolean): Promise<Routine>;
  run(projectId: string, routineId: string): Promise<RoutineRunResult>;
  templates(): Promise<RoutineTemplate[]>;
  stepCatalog(): Promise<RoutineStepOption[]>;
  fromTemplate(projectId: string, templateId: string): Promise<Routine>;
}

const anySnapshotSchema = snapshotOf(z.unknown());

export function createRoutineApi(client: EngineClient): RoutineApi {
  return {
    list: async (projectId) => (await client.request('routine.list', { projectId }, routineListSchema)).routines,
    get: async (projectId, routineId) =>
      (await client.request('routine.get', { projectId, routineId }, routineGetSchema)).routine,
    save: async (projectId, routine) =>
      (await client.request('routine.save', { projectId, routine }, routineGetSchema)).routine,
    remove: async (projectId, routineId) => {
      await client.request('routine.delete', { projectId, routineId }, routineDeletedSchema);
    },
    duplicate: async (projectId, routineId) =>
      (await client.request('routine.duplicate', { projectId, routineId }, routineGetSchema)).routine,
    setEnabled: async (projectId, routineId, enabled) =>
      (await client.request('routine.setEnabled', { projectId, routineId, enabled }, routineGetSchema)).routine,
    run: async (projectId, routineId) => {
      const snapshot = await followRun(
        engineRunSource(client, anySnapshotSchema),
        async () => (await client.request('routine.run', { projectId, routineId }, runStartedSchema)).runId
      ).done;
      return { runId: snapshot.runId, state: snapshot.state };
    },
    templates: async () => (await client.request('routine.templates', {}, routineTemplatesSchema)).templates,
    stepCatalog: async () => (await client.request('routine.steps.catalog', {}, routineStepCatalogSchema)).steps,
    fromTemplate: async (projectId, templateId) =>
      (await client.request('routine.fromTemplate', { projectId, templateId }, routineGetSchema)).routine
  };
}
