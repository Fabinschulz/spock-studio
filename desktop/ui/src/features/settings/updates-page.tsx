import { errorMessage, openExternalLink, tauriEngineClient } from '@/shared/api';
import { InlineNotice, Page, PageSection, ResourceView, SelectInput } from '@/shared/components';
import { app } from '@/shared/config/app';
import { useAsyncResource } from '@/shared/hooks';
import { useLocale } from '@/shared/i18n';
import type { UpdatePreferences } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';

import { createUpdatesApi, type UpdateCheck } from './service/updates-api';
import styles from './updates-page.module.scss';

const LAST_CHECK_KEY = 'spock.updates.lastCheckedAt';

export function UpdatesPage() {
  const { t, locale } = useLocale();
  const api = useMemo(() => createUpdatesApi(tauriEngineClient), []);
  const load = useCallback(() => api.getPreferences(), [api]);
  const prefs = useAsyncResource(load);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<UpdateCheck | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const [lastCheckedAt, setLastCheckedAt] = useState<string | null>(() => localStorage.getItem(LAST_CHECK_KEY));
  const autoRan = useRef(false);

  const check = async () => {
    setBusy(true);
    setError(null);
    try {
      const next = await api.check();
      setResult(next);
      const stamp = next.checkedAt;
      localStorage.setItem(LAST_CHECK_KEY, stamp);
      setLastCheckedAt(stamp);
    } catch (err) {
      setError(errorMessage(err, t('updates.checkError')));
    } finally {
      setBusy(false);
    }
  };

  const savePrefs = async (patch: Partial<Pick<UpdatePreferences, 'autoCheck' | 'intervalHours'>>) => {
    setBusy(true);
    setError(null);
    setMessage(null);
    try {
      await api.setPreferences(patch);
      prefs.reload?.();
      setMessage(t('updates.saved'));
    } catch (err) {
      setError(errorMessage(err, t('updates.saveError')));
    } finally {
      setBusy(false);
    }
  };

  const loadedPrefs = prefs.status === 'ready' ? prefs.value : null;

  useEffect(() => {
    if (autoRan.current || !loadedPrefs?.autoCheck) return;
    autoRan.current = true;
    const last = lastCheckedAt ? Date.parse(lastCheckedAt) : 0;
    const due = !last || Date.now() - last >= loadedPrefs.intervalHours * 3_600_000;
    if (due) queueMicrotask(() => void check());
    // eslint-disable-next-line react-hooks/exhaustive-deps -- uma consulta automática quando as preferências carregam
  }, [loadedPrefs, lastCheckedAt]);

  const intervalLabel = (hours: number) => {
    if (hours === 6) return t('updates.hours6');
    if (hours === 12) return t('updates.hours12');
    if (hours === 24) return t('updates.hours24');
    if (hours === 168) return t('updates.hours168');
    return `${hours}h`;
  };

  const formatChecked = (value: string | null) => {
    if (!value) return null;
    try {
      return new Intl.DateTimeFormat(locale, { dateStyle: 'short', timeStyle: 'short' }).format(new Date(value));
    } catch {
      return value;
    }
  };

  return (
    <Page
      title={t('updates.title')}
      meta="Configurações"
      description={t('updates.description')}
      details="A verificação consulta o canal configurado neste computador. Instalar ou adiar a atualização fica para o host quando houver pacote disponível."
    >
      {error ? <InlineNotice tone="danger">{error}</InlineNotice> : null}
      {message ? <InlineNotice tone="success">{message}</InlineNotice> : null}

      <PageSection title={t('updates.current')}>
        <p className={styles.version}>
          {app.name} v{app.version}
        </p>
        {formatChecked(lastCheckedAt) ? (
          <p className={styles.meta}>{t('updates.lastChecked', { at: formatChecked(lastCheckedAt)! })}</p>
        ) : null}
        <div className={styles.actions}>
          <Button type="button" disabled={busy} onClick={() => void check()}>
            {busy ? t('updates.checking') : t('updates.check')}
          </Button>
        </div>
      </PageSection>

      <ResourceView resource={prefs} loading={t('updates.checking')} fallbackError={t('updates.checking')}>
        {(value) => (
          <PageSection title={t('updates.autoCheck')} description={t('updates.autoCheckHint')}>
            <div className={styles.preferences}>
              <Button
                type="button"
                variant={value.autoCheck ? 'contained' : 'outlined'}
                color="inherit"
                disabled={busy}
                onClick={() => void savePrefs({ autoCheck: !value.autoCheck })}
              >
                {value.autoCheck ? t('notifications.on') : t('notifications.off')}
              </Button>
              <SelectInput
                label={t('updates.interval')}
                value={String(value.intervalHours)}
                disabled={busy || !value.autoCheck}
                onChange={(event) => void savePrefs({ intervalHours: Number(event.target.value) })}
                options={(value.intervals ?? [6, 12, 24, 168]).map((hours) => ({
                  value: String(hours),
                  label: intervalLabel(hours)
                }))}
              />
            </div>
          </PageSection>
        )}
      </ResourceView>

      {result ? (
        <PageSection title={result.latestVersion ? `v${result.latestVersion}` : t('updates.none')}>
          {result.error ? <InlineNotice tone="info">{result.error}</InlineNotice> : null}
          {!result.error && result.newerAvailable ? (
            <InlineNotice tone="success">{t('updates.newer')}</InlineNotice>
          ) : null}
          {!result.error && !result.newerAvailable ? (
            <InlineNotice tone="info">{t('updates.none')}</InlineNotice>
          ) : null}
          {result.releaseUrl ? (
            <Button type="button" variant="text" size="small" onClick={() => void openExternalLink(result.releaseUrl!)}>
              {result.releaseName ?? result.releaseUrl}
            </Button>
          ) : null}
          {result.notes ? <pre className={styles.notes}>{result.notes}</pre> : null}
        </PageSection>
      ) : null}

      <PageSection title={t('updates.integrityTitle')}>
        <InlineNotice tone="info">{t('updates.integrity')}</InlineNotice>
      </PageSection>
    </Page>
  );
}
