import { AppIcon, EmptyPanel, PageSection, StatusChip } from '@/shared/components';
import type { Discovery } from '@/shared/schema';

import { CONFIDENCE_LABEL } from '../../domain/profile-labels';
import styles from '../../project-page.module.scss';

/** Os ambientes de IA que a leitura achou na pasta e se o Spock os suporta. */
export function AiEnvironmentsSection({ discovery }: { discovery: Discovery }) {
  const { aiEnvironments, declaredAiEnvironments } = discovery;

  return (
    <PageSection
      variant="panel"
      title="Ambientes de IA detectados"
      description="Ferramentas de IA que deixaram arquivos neste projeto."
    >
      {aiEnvironments.length === 0 ? (
        <EmptyPanel compact icon={<AppIcon name="agent" size="lg" />} title="Nenhum ambiente de IA detectado">
          A leitura não achou arquivos de nenhuma ferramenta de IA conhecida na pasta.
        </EmptyPanel>
      ) : (
        <ul className={styles.rows} aria-label="Ambientes de IA detectados">
          {aiEnvironments.map((environment) => (
            <li key={environment.id} className={styles.row}>
              <span>
                <span className={styles.rowTitle}>{environment.name}</span>
                <span className={styles.meta}> · {CONFIDENCE_LABEL[environment.confidence]}</span>
              </span>
              <StatusChip tone={environment.supported ? 'success' : 'warning'}>
                {environment.supported ? 'Suportado' : 'Sem suporte do Spock'}
              </StatusChip>
            </li>
          ))}
        </ul>
      )}
      {declaredAiEnvironments.length > 0 ? (
        <p className={styles.meta}>Declarados na configuração do projeto: {declaredAiEnvironments.join(', ')}.</p>
      ) : null}
    </PageSection>
  );
}
