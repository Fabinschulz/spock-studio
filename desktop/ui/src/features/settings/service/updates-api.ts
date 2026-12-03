import type { EngineClient } from '@/shared/api';
import { z } from 'zod';

export const updateCheckSchema = z.object({
  currentVersion: z.string(),
  latestVersion: z.string().nullable(),
  newerAvailable: z.boolean(),
  releaseUrl: z.string().nullable(),
  releaseName: z.string().nullable(),
  notes: z.string().nullable(),
  checkedAt: z.string(),
  error: z.string().nullable()
});

export type UpdateCheck = z.infer<typeof updateCheckSchema>;

export function createUpdatesApi(client: EngineClient) {
  return {
    check: async () => client.request('settings.updates.check', {}, updateCheckSchema)
  };
}
