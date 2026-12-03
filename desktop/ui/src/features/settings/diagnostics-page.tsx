import { ErrorReportingSection } from '@/features/error-reporting';
import type { EngineClient } from '@/shared/api';
import { Disclosure, Page, PageSection } from '@/shared/components';
import { app } from '@/shared/config/app';
import { useAsyncResource, useCopyToClipboard, useEngineStatus } from '@/shared/hooks';
import { useLocale } from '@/shared/i18n';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useMemo } from 'react';

import { DiagnosticChecksSection } from './components/diagnostic-checks-section';
import { DiagnosticLogSection } from './components/diagnostic-log-section';
import styles from './diagnostics-page.module.scss';
import { buildChecks } from './domain/diagnostic-checks';
import { collapseRepeats } from './domain/diagnostic-log';
import { buildDiagnostics, formatDiagnostics } from './domain/diagnostics-report';
import { createAiToolsApi } from './service/ai-tools-api';
import { readDiagnosticLog } from './service/diagnostic-log-api';
import { createModelApi } from './service/model-api';

const NOT_READY = () => Promise.reject(new Error('O motor não está pronto.'));

export function DiagnosticsPage({ client }: { client: EngineClient }) {
  const { t } = useLocale();
  const engine = useEngineStatus();
  const { state, copy } = useCopyToClipboard({ resetAfterMs: 4000 });
  const modelApi = useMemo(() => createModelApi(client), [client]);
  const toolsApi = useMemo(() => createAiToolsApi(client), [client]);

  // Só pergunta ao motor quando ele está pronto, e pergunta de novo quando ele fica pronto.
  const engineReady = engine.hosted && engine.status === 'ready';
  const readConnection = useCallback(
    () => (engineReady ? modelApi.connection() : NOT_READY()),
    [engineReady, modelApi]
  );
  const readTools = useCallback(() => (engineReady ? toolsApi.list() : NOT_READY()), [engineReady, toolsApi]);
  const readLog = useCallback(
    async () => (engine.hosted ? collapseRepeats(await readDiagnosticLog()) : []),
    [engine.hosted]
  );
  const connection = useAsyncResource(readConnection);
  const tools = useAsyncResource(readTools);
  const log = useAsyncResource(readLog);

  const checks = buildChecks({ engine, connection, tools });
  const lines = buildDiagnostics({ appName: app.name, version: app.version, userAgent: navigator.userAgent });
  const [version, browser] = lines;
  const report = () => formatDiagnostics({ checks, lines, log: log.status === 'ready' ? log.value : [] });
  const recheck = () => {
    connection.reload();
    tools.reload();
    log.reload();
  };

  const copyFeedback =
    state === 'copied' ? t('diagnostics.copied') : state === 'failed' ? t('diagnostics.copyFailed') : '';

  return (
    <Page title={t('diagnostics.title')} description={t('diagnostics.description')}>
      <DiagnosticChecksSection
        checks={checks}
        tools={tools.status === 'ready' ? tools.value : null}
        onRecheck={recheck}
      />

      <PageSection
        title={t('diagnostics.supportTitle')}
        description={t('diagnostics.supportDescription')}
        action={
          <div className={styles.copy}>
            <p className={styles.hint} role="status">
              {copyFeedback}
            </p>
            <Button variant="outlined" onClick={() => void copy(report())}>
              {t('diagnostics.copy')}
            </Button>
          </div>
        }
      >
        <dl className={styles.lines}>
          <div className={styles.line}>
            <dt className={styles.label}>{version.label}</dt>
            <dd className={styles.value}>{version.value}</dd>
          </div>
        </dl>
        <Disclosure summary={browser.label}>
          <p className={styles.value}>{browser.value}</p>
        </Disclosure>
      </PageSection>

      <ErrorReportingSection />

      <DiagnosticLogSection log={log} hosted={engine.hosted} />
    </Page>
  );
}
