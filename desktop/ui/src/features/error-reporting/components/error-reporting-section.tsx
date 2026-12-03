import { Disclosure, InlineNotice, PageSection } from '@/shared/components';
import { useLocale } from '@/shared/i18n';
import { Checkbox } from '@mariliz/ui-kit';

import type { Reporter } from '../domain/reporter';
import { useErrorReporting } from '../hooks/use-error-reporting';
import { reporter as defaultReporter } from '../service/reporting';
import styles from './error-reporting-section.module.scss';

/** Ligado por padrão (ADR-0012): a pessoa vê o que sai e desliga quando quiser. */
export function ErrorReportingSection({ reporter = defaultReporter }: { reporter?: Reporter }) {
  const { t } = useLocale();
  const { available, remembers, enabled, busy, error, change } = useErrorReporting(reporter);
  const sent = [t('errorReporting.sent0'), t('errorReporting.sent1')];
  const neverSent = [
    t('errorReporting.never0'),
    t('errorReporting.never1'),
    t('errorReporting.never2'),
    t('errorReporting.never3'),
    t('errorReporting.never4')
  ];

  return (
    <PageSection title={t('errorReporting.title')} description={t('errorReporting.description')}>
      {!available ? <InlineNotice tone="info">{t('errorReporting.unavailable')}</InlineNotice> : null}
      {available && !remembers ? <InlineNotice tone="warning">{t('errorReporting.noStorage')}</InlineNotice> : null}

      <Checkbox
        label={t('errorReporting.checkbox')}
        description={t('errorReporting.checkboxHint')}
        checked={enabled}
        disabled={!available || !remembers || busy}
        onChange={(event) => void change(event.target.checked)}
      />

      <p className={styles.status} role="status">
        {busy ? t('errorReporting.applying') : null}
      </p>
      {error ? <InlineNotice tone="warning">{error}</InlineNotice> : null}

      <Disclosure summary={t('errorReporting.disclosure')}>
        <div className={styles.lists}>
          <div>
            <h3 className={styles.listTitle}>{t('errorReporting.sentTitle')}</h3>
            <ul className={styles.list}>
              {sent.map((text) => (
                <li key={text}>{text}</li>
              ))}
            </ul>
          </div>
          <div>
            <h3 className={styles.listTitle}>{t('errorReporting.neverTitle')}</h3>
            <ul className={styles.list}>
              {neverSent.map((text) => (
                <li key={text}>{text}</li>
              ))}
            </ul>
          </div>
        </div>
      </Disclosure>
    </PageSection>
  );
}
