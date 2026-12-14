import { MetricGrid, MetricItem } from '@/shared/components';

import type { StatusFilter } from '../domain/hub-filter';

export function HubOverviewMetrics({ counts }: { counts: Record<StatusFilter, number> }) {
  return (
    <MetricGrid aria-label="Resumo das conexões" density="compact">
      <MetricItem label="No catálogo" value={counts.all} />
      <MetricItem
        label="Conectadas"
        value={counts.connected}
        tone={counts.connected > 0 ? 'success' : 'neutral'}
      />
      <MetricItem
        label="Precisam de atenção"
        value={counts.attention}
        tone={counts.attention > 0 ? 'warning' : 'neutral'}
      />
      <MetricItem label="Disponíveis" value={counts.available} />
    </MetricGrid>
  );
}