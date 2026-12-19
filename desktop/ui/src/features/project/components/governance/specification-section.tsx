import { PageSection, StatusChip } from '@/shared/components';
import type { Discovery } from '@/shared/schema';

import { specificationRead } from '../../domain/specification-read';
import styles from '../../project-page.module.scss';

/** O estado que o motor leu da especificação do Spock neste projeto; só leitura. */
export function SpecificationSection({ specification }: { specification: Discovery['specification'] }) {
  const read = specificationRead(specification);

  return (
    <PageSection
      variant="panel"
      title="Especificação do Spock"
      description="O conjunto de regras e componentes que o Spock aplicou neste projeto."
      action={<StatusChip tone={read.tone}>{read.label}</StatusChip>}
    >
      <p className={styles.meta}>{read.meaning}</p>
      {read.facts.length > 0 ? (
        <ul className={styles.plainList} aria-label="Dados da especificação">
          {read.facts.map((fact) => (
            <li key={fact}>{fact}</li>
          ))}
        </ul>
      ) : null}
      {read.problems.length > 0 ? (
        <ul className={styles.plainList} aria-label="Problemas da especificação">
          {read.problems.map((problem) => (
            <li key={problem} className={styles.warning}>
              {problem}
            </li>
          ))}
        </ul>
      ) : null}
    </PageSection>
  );
}
