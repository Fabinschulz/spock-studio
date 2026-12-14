import { tauriEngineClient } from '@/shared/api';
import { InlineNotice, Page, PageSection, ResourceView } from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import { useLocale } from '@/shared/i18n';
import type { NotificationPreferences } from '@/shared/schema';
import { useCallback, useMemo, useState } from 'react';

import { PreferenceList, PreferenceRow } from './components/preference-row';
import { createNotificationsApi } from './service/notifications-api';

export function NotificationsPage() {
  const { t } = useLocale();
  const api = useMemo(() => createNotificationsApi(tauriEngineClient), []);
  const load = useCallback(() => api.get(), [api]);
  const resource = useAsyncResource(load);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const state = (on: boolean) => (on ? t('notifications.on') : t('notifications.off'));

  const save = async (patch: Partial<NotificationPreferences>) => {
    setBusy(true);
    setError(null);
    setMessage(null);
    try {
      await api.set(patch);
      resource.reload?.();
      setMessage(t('notifications.saved'));
    } catch (err) {
      setError(err instanceof Error ? err.message : t('notifications.saveError'));
    } finally {
      setBusy(false);
    }
  };

  return (
    <Page
      title={t('notifications.title')}
      meta="Configurações"
      description={t('notifications.description')}
      details="Estas preferências ficam neste computador. Avisos do sistema operacional dependem do host e das permissões do sistema."
    >
      {message ? <InlineNotice tone="success">{message}</InlineNotice> : null}
      {error ? <InlineNotice tone="danger">{error}</InlineNotice> : null}
      <ResourceView
        resource={resource}
        loading={t('notifications.loading')}
        fallbackError={t('notifications.loadError')}
      >
        {(value) => (
          <PageSection title={t('notifications.sectionTitle')} description={t('notifications.sectionHint')}>
            <PreferenceList>
              <PreferenceRow
                label={t('notifications.approval')}
                description={t('notifications.approvalHint')}
                checked={value.approval}
                disabled={busy}
                stateLabel={state(value.approval)}
                onChange={(checked) => void save({ approval: checked })}
              />
              <PreferenceRow
                label={t('notifications.routineFailed')}
                description={t('notifications.routineFailedHint')}
                checked={value.routineFailed}
                disabled={busy}
                stateLabel={state(value.routineFailed)}
                onChange={(checked) => void save({ routineFailed: checked })}
              />
              <PreferenceRow
                label={t('notifications.syncFinished')}
                description={t('notifications.syncFinishedHint')}
                checked={value.syncFinished}
                disabled={busy}
                stateLabel={state(value.syncFinished)}
                onChange={(checked) => void save({ syncFinished: checked })}
              />
            </PreferenceList>
          </PageSection>
        )}
      </ResourceView>
    </Page>
  );
}
