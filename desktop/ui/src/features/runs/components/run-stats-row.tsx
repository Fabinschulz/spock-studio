import { MetricGrid, MetricItem } from '@/shared/components';
import type { RunList } from '@/shared/schema';

type Summary = RunList['summary'];

export function RunStatsRow({ summary }: { summary: Summary }) {
  return (
    <MetricGrid aria-label="Resumo das execuções" density="compact">
      <MetricItem
        label="Total"
        value={summary.total}
        hint={
          summary.awaitingApproval > 0
            ? `${summary.awaitingApproval} aguardando aprovação`
            : undefined
        }
      />
      <MetricItem
        label="Em andamento"
        value={summary.running}
        tone={summary.running > 0 ? 'info' : 'neutral'}
      />
      <MetricItem
        label="Concluídas"
        value={summary.completed}
        tone={summary.completed > 0 ? 'success' : 'neutral'}
      />
      <MetricItem
        label="Com erro"
        value={summary.failed}
        tone={summary.failed > 0 ? 'danger' : 'neutral'}
      />
    </MetricGrid>
  );
}