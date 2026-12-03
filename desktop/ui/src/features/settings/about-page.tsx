import { EmptyState, Page, PageSection, ResourceView } from '@/shared/components';
import { app } from '@/shared/config/app';
import { useAsyncResource, useEngineStatus } from '@/shared/hooks';
import { useLocale } from '@/shared/i18n';
import { useCallback } from 'react';

import styles from './about-page.module.scss';
import { readThirdPartyNotices, type ThirdPartyNotices } from './service/notices-api';

export const PRODUCT_MEANING = 'System of Programming, Organization, Code and Knowledge';

export function AboutPage() {
  const { t } = useLocale();
  const engine = useEngineStatus();
  const read = useCallback(
    async (): Promise<ThirdPartyNotices | null> => (engine.hosted ? readThirdPartyNotices() : null),
    [engine.hosted]
  );
  const notices = useAsyncResource(read);
  const tagline = `${app.tagline.charAt(0).toLowerCase()}${app.tagline.slice(1)}`;

  return (
    <Page title={t('about.title')} description={t('about.description', { name: app.name, tagline })}>
      <PageSection title={t('about.appSection')}>
        <p>{t('about.appBody', { name: app.name, version: app.version, meaning: PRODUCT_MEANING })}</p>
      </PageSection>

      <PageSection title={t('about.noticesTitle')} description={t('about.noticesDescription')}>
        <ResourceView resource={notices} loading={t('about.loading')} fallbackError={t('about.loadError')}>
          {(value) =>
            value === null ? (
              <EmptyState>{t('about.emptyHost')}</EmptyState>
            ) : (
              <>
                <p className={styles.summary}>
                  {t(value.complete ? 'about.summaryComplete' : 'about.summaryPartial', {
                    count: value.components
                  })}
                  {t('about.summaryWhere')}
                </p>
                {/* Bloco rolável: precisa de foco para quem navega só pelo teclado. */}
                {/* eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex */}
                <pre className={styles.notices} tabIndex={0} aria-label={t('about.noticesAria')}>
                  {value.text}
                </pre>
              </>
            )
          }
        </ResourceView>
      </PageSection>
    </Page>
  );
}
