import { tauriEngineClient } from '@/shared/api';
import { InlineNotice, Page, PageSection, ResourceView } from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import { useLocale } from '@/shared/i18n';
import type { NotificationPreferences } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useMemo, useState } from 'react';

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
      setMessage('Preferências salvas.');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Não foi possível salvar as preferências.');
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
        loading="Lendo as preferências…"
        fallbackError="Não foi possível ler as preferências."
      >
        {(value) => (
          <PageSection
            title="Avisos do sistema"
            description="Os textos são genéricos de propósito: nada do projeto sai para a central de notificações."
          >
            <PreferenceRow
              label="Aprovação pendente"
              description="Quando uma execução espera a sua decisão e a janela não está à vista."
              checked={value.approval}
              disabled={busy}
              onChange={(checked) => void save({ approval: checked })}
            />
            <PreferenceRow
              label="Falha de rotina"
              description="Quando uma rotina termina com falha."
              checked={value.routineFailed}
              disabled={busy}
              onChange={(checked) => void save({ routineFailed: checked })}
            />
            <PreferenceRow
              label="Sincronização concluída"
              description="Quando uma sincronização de integração termina com sucesso ou parcialmente."
              checked={value.syncFinished}
              disabled={busy}
              onChange={(checked) => void save({ syncFinished: checked })}
            />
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
  return (
    <div style={{ display: 'grid', gap: '0.35rem', marginBottom: '1rem' }}>
      <strong>{label}</strong>
      <p style={{ margin: 0, color: 'var(--text-muted)', fontSize: 'var(--font-size-sm)' }}>{description}</p>
      <Button type="button" variant="outlined" color="inherit" disabled={disabled} onClick={() => onChange(!checked)}>
        {checked ? 'Ativado' : 'Desativado'}
      </Button>
    </div>
  );
}
