import { EmptyState, PageSection } from '@/shared/components/ui';
import type { WorkflowSnapshot } from '@/shared/schema';

import type { ExecutionLayout } from '../../domain/execution-layout';
import type { EvidenceView } from '../../domain/run-workspace';
import { LimitationsSection } from '../result/result-sections';
import { EvidenceList } from './evidence-list';
import styles from './evidence-tab.module.scss';
import { VerificationSection } from './verification-section';

/** As evidências que sustentam o resultado e como ele foi verificado, com as limitações que o motor registrou. */
export function EvidenceTab({
  layout,
  result,
  evidence
}: {
  layout: ExecutionLayout;
  result: WorkflowSnapshot['result'];
  evidence: readonly EvidenceView[];
}) {
  const limitations = result?.limitations ?? [];
  return (
    <>
      {layout.showEvidence ? (
        <PageSection title={`Evidências (${evidence.length})`}>
          {evidence.length > 0 ? (
            <>
              {result === null ? <p>O texto de cada trecho aparece quando a execução termina.</p> : null}
              <EvidenceList items={evidence} />
            </>
          ) : (
            <EmptyState>Nenhuma evidência nesta execução.</EmptyState>
          )}
        </PageSection>
      ) : null}
      {layout.showVerification ? (
        <PageSection title="Como isto foi verificado">
          <VerificationSection evaluation={result?.evaluation} limitations={limitations} />
          {layout.showLimitations ? (
            <>
              <h3 className={styles.limitationsTitle}>Limitações ({limitations.length})</h3>
              <LimitationsSection limitations={limitations} />
            </>
          ) : null}
        </PageSection>
      ) : null}
    </>
  );
}
