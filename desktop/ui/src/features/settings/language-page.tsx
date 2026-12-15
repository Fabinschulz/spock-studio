import { errorMessage, tauriEngineClient } from '@/shared/api';
import { InlineNotice, Page, PageSection } from '@/shared/components';
import { UI_LOCALES, useLocale, type UiLocale } from '@/shared/i18n';
import { Button } from '@mariliz/ui-kit';
import { useMemo, useState } from 'react';

import styles from './language-page.module.scss';
import { createLocaleApi } from './service/locale-api';

export function LanguagePage() {
  const { locale, agentsLocale, setLocale, setAgentsLocale, t } = useLocale();
  const api = useMemo(() => createLocaleApi(tauriEngineClient), []);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const persist = async (nextUi: UiLocale, nextAgents: UiLocale) => {
    setBusy(true);
    setError(null);
    setMessage(null);
    try {
      await api.set({ uiLocale: nextUi, agentsLocale: nextAgents });
      setLocale(nextUi);
      setAgentsLocale(nextAgents);
      setMessage(t('language.saved'));
    } catch (err) {
      setError(errorMessage(err, t('language.saveError')));
    } finally {
      setBusy(false);
    }
  };

  return (
    <Page
      title={t('language.title')}
      meta="Configurações"
      description={t('language.description')}
      details="A língua da interface e a língua pedida aos agentes ficam neste computador. Algumas telas ainda misturam textos fixos com as chaves traduzidas."
    >
      <InlineNotice tone="info">{t('language.partialNotice')}</InlineNotice>
      {message ? <InlineNotice tone="success">{message}</InlineNotice> : null}
      {error ? <InlineNotice tone="danger">{error}</InlineNotice> : null}

      <PageSection title={t('language.uiLabel')}>
        <div className={styles.choiceRow}>
          {UI_LOCALES.map((option) => (
            <Button
              key={option}
              type="button"
              variant={locale === option ? 'contained' : 'outlined'}
              color="inherit"
              disabled={busy}
              onClick={() => void persist(option, agentsLocale)}
            >
              {t(option === 'pt-BR' ? 'language.ptBR' : 'language.en')}
            </Button>
          ))}
        </div>
      </PageSection>

      <PageSection title={t('language.agentsLabel')} description={t('language.agentsHint')}>
        <div className={styles.choiceRow}>
          {UI_LOCALES.map((option) => (
            <Button
              key={option}
              type="button"
              variant={agentsLocale === option ? 'contained' : 'outlined'}
              color="inherit"
              disabled={busy}
              onClick={() => void persist(locale, option)}
            >
              {t(option === 'pt-BR' ? 'language.ptBR' : 'language.en')}
            </Button>
          ))}
        </div>
      </PageSection>
    </Page>
  );
}
