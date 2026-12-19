import { StatusChip, SurfaceCard } from '@/shared/components';
import type { SelectedProject } from '@/features/project-selection';
import type { Connector, ProjectIntegration } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';

import { summarizeProject } from '../../domain/project-summary';
import styles from './project-summary.module.scss';

/** Quem é o projeto aberto e como anda a leitura das fontes dele, em poucos fatos: o detalhe de cada fonte vem abaixo. */
export function ProjectSummary({
  project,
  integrations,
  connectors
}: {
  project: SelectedProject;
  integrations: readonly ProjectIntegration[];
  connectors: readonly Connector[];
}) {
  const { state, sources, lastSyncAt } = summarizeProject(integrations, connectors);

  return (
    <SurfaceCard tone="flush" aria-label="Resumo do projeto" className={styles.card}>
      <dl className={styles.facts}>
        <div className={styles.fact}>
          <dt>Pasta</dt>
          <dd className={styles.path}>{project.displayPath}</dd>
        </div>
        <div className={styles.fact}>
          <dt>Identificador</dt>
          <dd className={styles.mono}>{project.projectId}</dd>
        </div>
        <div className={styles.fact}>
          <dt>Fontes vinculadas</dt>
          <dd>{sources.length === 0 ? 'Nenhuma' : sources.join(', ')}</dd>
        </div>
        <div className={styles.fact}>
          <dt>Situação</dt>
          <dd>
            <StatusChip tone={state.tone}>{state.label}</StatusChip>
          </dd>
        </div>
        <div className={styles.fact}>
          <dt>Última sincronização</dt>
          <dd>{lastSyncAt ? formatEngineDate(lastSyncAt) : 'Ainda não sincronizado'}</dd>
        </div>
      </dl>
    </SurfaceCard>
  );
}
