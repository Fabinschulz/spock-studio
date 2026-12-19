import { PageSection } from '@/shared/components';
import type { AssessmentPlanVersion } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';

import { changeSummary, versionLabel } from '../../domain/plan-versions';
import styles from '../assessment.module.scss';

export function VersionsCard({ versions }: { versions: AssessmentPlanVersion[] }) {
  return (
    <PageSection title="Versões aprovadas">
      {versions.length === 0 ? (
        <p className={styles.muted}>
          Nenhuma versão aprovada ainda. A versão nasce quando você aprova e manda executar, e fica guardada como foi
          aprovada.
        </p>
      ) : (
        <ol className={styles.versions} aria-label="Versões aprovadas do plano">
          {[...versions].reverse().map((version) => (
            <li key={version.number} className={styles.versionItem}>
              <strong>{versionLabel(version)}</strong>
              <span className={styles.muted}>
                {`Aprovada ${formatEngineDate(version.approvedAt)}. ${changeSummary(
                  version,
                  versions.find((item) => item.number === version.number - 1)
                )}`}
              </span>
            </li>
          ))}
        </ol>
      )}
    </PageSection>
  );
}
