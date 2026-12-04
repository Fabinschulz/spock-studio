import type { EngineClient } from '@/shared/api';
import { updatePreferencesSchema } from '@/shared/schema';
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
export type UpdatePreferences = z.infer<typeof updatePreferencesSchema>;

export function createUpdatesApi(client: EngineClient) {
  return {
    getPreferences: async () => client.request('settings.updates.get', {}, updatePreferencesSchema),
    setPreferences: async (patch: Partial<Pick<UpdatePreferences, 'autoCheck' | 'intervalHours'>>) =>
      client.request('settings.updates.set', patch, updatePreferencesSchema),
    check: async () => client.request('settings.updates.check', {}, updateCheckSchema)
  };
}
