import { runUntilDone, type EngineClient } from '@/shared/api';
import {
  gitIgnorePlanSchema,
  gitIgnoreSnapshotSchema,
  runStartedSchema,
  type GitIgnorePlan,
  type GitIgnoreResult
} from '@/shared/schema';

export interface GitIgnoreApi {
  plan(projectId: string): Promise<GitIgnorePlan>;
  apply(projectId: string, planId: string): Promise<GitIgnoreResult>;
  revert(projectId: string, runId: string): Promise<void>;
}

export function createGitIgnoreApi(client: EngineClient): GitIgnoreApi {
  return {
    plan: (projectId) => client.request('gitignore.plan', { projectId }, gitIgnorePlanSchema),
    apply: async (projectId, planId) => {
      const runId = await runUntilDone(
        client,
        async () => (await client.request('gitignore.apply', { projectId, planId }, runStartedSchema)).runId
      );
      const snapshot = await client.request('run.snapshot', { runId }, gitIgnoreSnapshotSchema);
      if (!snapshot.result) throw new Error('sem resultado');
      return snapshot.result;
    },
    revert: async (projectId, runId) => {
      await runUntilDone(
        client,
        async () => (await client.request('harness.revert', { projectId, runId }, runStartedSchema)).runId
      );
    }
  };
}
