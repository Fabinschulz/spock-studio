import { tauriEngineClient } from '@/shared/api';
import { InlineNotice, Page, PageSection, ResourceView } from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import { useLocale } from '@/shared/i18n';
import type { NotificationPreferences } from '@/shared/schema';
import { Checkbox } from '@mariliz/ui-kit';
import { useCallback, useMemo, useState } from 'react';

import styles from './notifications-page.module.scss';
import { createNotificationsApi } from './service/notifications-api';

export function NotificationsPage() {
  const { t } = useLocale();
  const api = useMemo(() => createNotificationsApi(tauriEngineClient), []);
  const load = useCallback(() => api.get(), [api]);
  const resource = useAsyncResource(load);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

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
    <Page title={t('notifications.title')} description={t('notifications.description')}>
      {message ? <InlineNotice tone="success">{message}</InlineNotice> : null}
      {error ? <InlineNotice tone="danger">{error}</InlineNotice> : null}
      <ResourceView
        resource={resource}
        loading={t('notifications.loading')}
        fallbackError={t('notifications.loadError')}
      >
        {(value) => (
          <PageSection title={t('notifications.sectionTitle')} description={t('notifications.sectionHint')}>
            <div className={styles.list}>
              <PreferenceRow
                label={t('notifications.approval')}
                description={t('notifications.approvalHint')}
                checked={value.approval}
                disabled={busy}
                onChange={(checked) => void save({ approval: checked })}
              />
              <PreferenceRow
                label={t('notifications.routineFailed')}
                description={t('notifications.routineFailedHint')}
                checked={value.routineFailed}
                disabled={busy}
                onChange={(checked) => void save({ routineFailed: checked })}
              />
              <PreferenceRow
                label={t('notifications.syncFinished')}
                description={t('notifications.syncFinishedHint')}
                checked={value.syncFinished}
                disabled={busy}
                onChange={(checked) => void save({ syncFinished: checked })}
              />
            </div>
          </PageSection>
        )}
      </ResourceView>
    </Page>
  );
}

function PreferenceRow({
  label,
  description,
  checked,
  disabled,
  onChange
}: {
  label: string;
  description: string;
  checked: boolean;
  disabled: boolean;
  onChange: (checked: boolean) => void;
}) {
  const { t } = useLocale();
  return (
    <div className={styles.row}>
      <p className={styles.title}>{label}</p>
      <p className={styles.description}>{description}</p>
      <Checkbox
        label={checked ? t('notifications.on') : t('notifications.off')}
        checked={checked}
        disabled={disabled}
        onChange={(_, next) => onChange(next)}
      />
    </div>
  );
}
