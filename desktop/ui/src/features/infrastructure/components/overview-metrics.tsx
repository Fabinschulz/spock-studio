import { SurfaceCard } from '@/shared/components';
import type { IacRuntimeStatus } from '@/shared/schema';

import styles from '../infrastructure-page.module.scss';
import { ENGINE_NAME, installationName, LIFECYCLE, RUNTIME_STATE } from '../domain/labels';

interface OverviewMetricsProps {
  runtime: IacRuntimeStatus;
  connected: number;
  connectionsTotal: number | null;
  projectName: string | null;
}

/** Painel resumo sem lib de gráficos: só o que a página já leu. */
export function OverviewMetrics({ runtime, connected, connectionsTotal, projectName }: OverviewMetricsProps) {
  const tool = runtime.project?.selected
    ? installationName(runtime.project.selected)
    : runtime.selected
      ? installationName(runtime.selected)
      : runtime.state === 'declined'
        ? 'Não instalada'
        : RUNTIME_STATE[runtime.state].label;
  const engineHint = runtime.selected
    ? ENGINE_NAME[runtime.selected.engine]
    : runtime.state === 'declined'
      ? 'Instalação recusada nesta máquina'
      : 'OpenTofu ou Terraform';
  const available = LIFECYCLE.filter((stage) => stage.available).length;

  return (
    <ul className={styles.metrics} aria-label="Resumo da infraestrutura">
      <li>
        <SurfaceCard className={styles.metricCard}>
          <p className={styles.metricLabel}>Ferramenta</p>
          <p className={styles.metricValue}>{tool}</p>
          <p className={styles.hint}>{engineHint}</p>
        </SurfaceCard>
      </li>
      <li>
        <SurfaceCard className={styles.metricCard}>
          <p className={styles.metricLabel}>Projeto</p>
          <p className={styles.metricValue}>{projectName ?? 'Nenhum aberto'}</p>
          <p className={styles.hint}>
            {projectName ? 'Requisitos e versão fixa abaixo' : 'Abra um projeto na tela inicial'}
          </p>
        </SurfaceCard>
      </li>
      <li>
        <SurfaceCard className={styles.metricCard}>
          <p className={styles.metricLabel}>Conexões cloud</p>
          <p className={styles.metricValue}>
            {connectionsTotal === null ? 'Sem dados' : `${connected}/${connectionsTotal}`}
          </p>
          <p className={styles.hint}>Ligadas / cadastradas</p>
        </SurfaceCard>
      </li>
      <li>
        <SurfaceCard className={styles.metricCard}>
          <p className={styles.metricLabel}>Ciclo</p>
          <p className={styles.metricValue}>
            {available}/{LIFECYCLE.length}
          </p>
          <p className={styles.hint}>Etapas disponíveis</p>
        </SurfaceCard>
      </li>
    </ul>
  );
}
