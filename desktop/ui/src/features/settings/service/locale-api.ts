import type { EngineClient } from '@/shared/api';
import { z } from 'zod';

const localePreferencesSchema = z.object({
  uiLocale: z.enum(['pt-BR', 'en']),
  agentsLocale: z.enum(['pt-BR', 'en'])
});

export type LocalePreferences = z.infer<typeof localePreferencesSchema>;

export function createLocaleApi(client: EngineClient) {
  return {
    get: async () => client.request('settings.locale.get', {}, localePreferencesSchema),
    set: async (preferences: Partial<LocalePreferences>) =>
      client.request('settings.locale.set', { ...preferences }, localePreferencesSchema)
  };
}
