import { tauriEngineClient } from '@/shared/api';
import { InlineNotice, Page, PageSection } from '@/shared/components';
import { app } from '@/shared/config/app';
import { useLocale } from '@/shared/i18n';
import { Button } from '@mariliz/ui-kit';
import { useMemo, useState } from 'react';

import { createUpdatesApi, type UpdateCheck } from './service/updates-api';

export function UpdatesPage() {
  const { t } = useLocale();
  const api = useMemo(() => createUpdatesApi(tauriEngineClient), []);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<UpdateCheck | null>(null);
  const [error, setError] = useState<string | null>(null);

  const check = async () => {
    setBusy(true);
    setError(null);
    try {
      setResult(await api.check());
    } catch (err) {
      setError(err instanceof Error ? err.message : t('updates.checking'));
    } finally {
      setBusy(false);
    }
  };

  return (
    <Page title={t('updates.title')} description={t('updates.description')}>
      {error ? <InlineNotice tone="danger">{error}</InlineNotice> : null}
      <PageSection title={t('updates.current')}>
        <p>
          {app.name} v{app.version}
        </p>
        <Button type="button" disabled={busy} onClick={() => void check()}>
          {busy ? t('updates.checking') : t('updates.check')}
        </Button>
      </PageSection>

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
            <p>
              <a href={result.releaseUrl} target="_blank" rel="noreferrer">
                {result.releaseName ?? result.releaseUrl}
              </a>
            </p>
          ) : null}
          {result.notes ? <pre style={{ whiteSpace: 'pre-wrap' }}>{result.notes}</pre> : null}
        </PageSection>
      ) : null}

      <PageSection title="Integridade">
        <InlineNotice tone="info">{t('updates.integrity')}</InlineNotice>
      </PageSection>
    </Page>
  );
}
