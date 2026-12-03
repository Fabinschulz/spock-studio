import { InlineNotice } from '@/shared/components';
import { useLocale } from '@/shared/i18n';
import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';
import { Link } from 'react-router';

import type { Reporter } from '../domain/reporter';
import { markNoticeSeen, noticeSeen, readConsent } from '../service/consent-store';
import { reporter as defaultReporter } from '../service/reporting';
import styles from './error-reporting-notice.module.scss';

/**
 * Como o envio vem ligado, a pessoa é avisada uma vez, na primeira tela, do que é enviado e de como desligar. Só aparece
 * quando o envio está de fato ligado: sem destino no build, ou já desligado, não há o que avisar.
 */
export function ErrorReportingNotice({ reporter = defaultReporter }: { reporter?: Reporter }) {
  const { t } = useLocale();
  const [visible, setVisible] = useState(() => reporter.available && readConsent() && !noticeSeen());
  if (!visible) return null;

  const dismiss = () => {
    markNoticeSeen();
    setVisible(false);
  };

  return (
    <InlineNotice tone="info" title={t('errorReporting.noticeTitle')}>
      <p className={styles.text}>{t('errorReporting.noticeBody')}</p>
      <p className={styles.actions}>
        <Link to={pathTo('settingsDiagnostics')} onClick={dismiss}>
          {t('errorReporting.noticeLink')}
        </Link>
        <Button type="button" variant="text" size="small" onClick={dismiss}>
          {t('errorReporting.noticeDismiss')}
        </Button>
      </p>
    </InlineNotice>
  );
}
