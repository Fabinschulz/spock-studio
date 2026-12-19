import { MetricGrid, MetricItem } from '@/shared/components';
import type { IacRuntimeStatus } from '@/shared/schema';

import { ENGINE_NAME, installationName, LIFECYCLE, RUNTIME_STATE } from '../../domain/labels';

interface OverviewMetricsProps {
  runtime: IacRuntimeStatus;
  connected: number;
  connectionsTotal: number | null;
  projectName: string | null;
}

/** Os quatro números que situam a tela; o que explica cada um está nas seções abaixo. */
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
      ? 'Recusada nesta máquina'
      : 'OpenTofu ou Terraform';
  const available = LIFECYCLE.filter((stage) => stage.available).length;

  return (
    <MetricGrid aria-label="Resumo da infraestrutura" density="compact">
      <MetricItem label="Ferramenta" value={tool} hint={engineHint} />
      <MetricItem
        label="Projeto"
        value={projectName ?? 'Nenhum aberto'}
        hint={projectName ? undefined : 'Abra um na Home'}
      />
      <MetricItem
        label="Conexões cloud"
        value={connectionsTotal === null ? 'Sem dados' : `${connected}/${connectionsTotal}`}
        hint="Ligadas / cadastradas"
      />
      <MetricItem label="Etapas do ciclo" value={`${available}/${LIFECYCLE.length}`} hint="Disponíveis" />
    </MetricGrid>
  );
}
