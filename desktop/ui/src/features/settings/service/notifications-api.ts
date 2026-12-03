import type { EngineClient } from '@/shared/api';
import { notificationPreferencesSchema, type NotificationPreferences } from '@/shared/schema';

export type NotificationsApi = {
  get(): Promise<NotificationPreferences>;
  set(preferences: Partial<NotificationPreferences>): Promise<NotificationPreferences>;
};

export function createNotificationsApi(client: EngineClient): NotificationsApi {
  return {
    get: async () => client.request('settings.notifications.get', {}, notificationPreferencesSchema),
    set: async (preferences) =>
      client.request('settings.notifications.set', { ...preferences }, notificationPreferencesSchema)
  };
}
