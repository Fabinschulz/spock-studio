import { Disclosure, PageSection, StatusChip, Term } from '@/shared/components';
import { useLocale } from '@/shared/i18n';
import type { AiTool } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { Link } from 'react-router';

import { CHECK_STATE, type CheckState, type DiagnosticCheck } from '../domain/diagnostic-checks';
import { AiToolList } from './ai-tool-list';
import styles from './diagnostic-checks-section.module.scss';
import { RestartEngine } from './restart-engine';

interface DiagnosticChecksSectionProps {
  checks: readonly DiagnosticCheck[];
  /** A lista que a verificação de ferramentas resume, quando o motor respondeu. */
  tools: readonly AiTool[] | null;
  onRecheck: () => void;
}

export function DiagnosticChecksSection({ checks, tools, onRecheck }: DiagnosticChecksSectionProps) {
  const { t } = useLocale();

  return (
    <PageSection
      title={t('diagnostics.checksTitle')}
      description={t('diagnostics.checksDescription')}
      action={
        <Button variant="outlined" onClick={onRecheck}>
          {t('diagnostics.recheck')}
        </Button>
      }
    >
      <ul className={styles.checks}>
        {checks.map((check) => {
          const state = CHECK_STATE[check.state];
          return (
            <li key={check.id} className={styles.check}>
              <p className={styles.header}>
                <span className={styles.title}>
                  {check.term ? <Term id={check.term}>{check.title}</Term> : check.title}
                </span>
                <StatusChip tone={state.tone}>{checkStateLabel(check.state, t)}</StatusChip>
              </p>
              <p className={styles.summary}>{check.summary}</p>
              {check.action ? <Link to={check.action.to}>{check.action.label}</Link> : null}
              {check.id === 'engine' ? <RestartEngine /> : null}
              {check.id === 'aiTools' && tools && tools.length > 0 ? (
                <Disclosure summary={t('diagnostics.toolsDisclosure')}>
                  <p className={styles.summary}>{t('diagnostics.toolsHint')}</p>
                  <AiToolList tools={tools} />
                </Disclosure>
              ) : null}
            </li>
          );
        })}
      </ul>
    </PageSection>
  );
}

function checkStateLabel(state: CheckState, t: (key: string) => string): string {
  return t(`diagnostics.checkState.${state}`);
}
