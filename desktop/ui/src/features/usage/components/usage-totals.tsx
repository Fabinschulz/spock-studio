import { MetricGrid, MetricItem } from '@/shared/components';
import type { RunUsage } from '@/shared/schema';

import { formatCount, formatDurationMs, formatUsd } from '../domain/usage-format';

/** Número em destaque, rótulo antes dele na ordem do documento: o leitor de tela ouve o que é antes de ouvir quanto. */
export function UsageTotals({ totals, costUsd }: { totals: RunUsage['totals']; costUsd: number }) {
  const failed = totals.failedRuns ?? 0;

  return (
    <MetricGrid aria-label="Resumo do período" density="compact">
      <MetricItem label="Execuções" value={formatCount(totals.runs)} />
      <MetricItem label="Chamadas ao modelo" value={formatCount(totals.calls)} />
      <MetricItem label="Tokens de entrada" value={formatCount(totals.inputTokens)} />
      <MetricItem label="Tokens de saída" value={formatCount(totals.outputTokens)} />
      <MetricItem label="Custo estimado (USD)" value={formatUsd(costUsd)} />
      <MetricItem label="Latência total" value={formatDurationMs(totals.durationMs ?? 0)} />
      <MetricItem label="Execuções com erro" value={formatCount(failed)} tone={failed > 0 ? 'danger' : 'neutral'} />
    </MetricGrid>
  );
}
