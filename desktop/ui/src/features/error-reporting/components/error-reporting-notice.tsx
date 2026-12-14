import { InlineNotice } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import type { Reporter } from '../domain/reporter';
import { markNoticeSeen, noticeSeen, readConsent } from '../service/consent-store';
import { reporter as defaultReporter } from '../service/reporting';
import styles from './error-reporting-notice.module.scss';

/**
 * Como o envio vem ligado, a pessoa é avisada uma vez, na primeira tela, do que é enviado e de como desligar. Só aparece
 * quando o envio está de fato ligado: sem destino no build, ou já desligado, não há o que avisar.
 */
export function ErrorReportingNotice({ reporter = defaultReporter }: { reporter?: Reporter }) {
  const [visible, setVisible] = useState(() => reporter.available && readConsent() && !noticeSeen());
  if (!visible) return null;

  const dismiss = () => {
    markNoticeSeen();
    setVisible(false);
  };

  return (
    <InlineNotice tone="info" title="Relatórios de erro anônimos">
      <p className={styles.text}>
        O Spock Studio envia ao time que o mantém um relatório de cada erro inesperado, sem chaves, caminhos de pasta,
        nomes de projeto nem o que você pede. Você pode desligar quando quiser.
      </p>
      <p className={styles.actions}>
        <Button type="button" variant="text" size="small" href={pathTo('settingsDiagnostics')} onClick={dismiss}>
          Ver o que é enviado e desligar
        </Button>
        <Button type="button" variant="text" size="small" onClick={dismiss}>
          Entendi
        </Button>
      </p>
    </InlineNotice>
  );
}
