import { MetricGrid, MetricItem } from '@/shared/components';
import type { Discovery } from '@/shared/schema';
import { CodeIcon, GitBranchIcon, LayersIcon, PlayIcon } from '@mariliz/ui-kit';

import { countCapabilities, countManaged, gitMetric, stackMetric } from '../domain/overview-summary';

/** Quatro números que dizem o estado do projeto de relance; o detalhe de cada um está na seção abaixo. */
export function OverviewMetrics({ discovery, runs }: { discovery: Discovery; runs: number }) {
  const git = gitMetric(discovery.git);
  const stack = stackMetric(discovery.stacks);

  return (
    <MetricGrid aria-label="Resumo rápido" density="compact">
      <MetricItem
        label="Capacidades"
        icon={<LayersIcon fontSize="inherit" />}
        iconTone="info"
        value={countCapabilities(discovery)}
        hint={`${countManaged(discovery)} gerenciadas pelo Spock`}
      />
      <MetricItem
        label="Execuções"
        icon={<PlayIcon fontSize="inherit" />}
        iconTone={runs > 0 ? 'success' : 'info'}
        value={runs}
        hint={runs === 0 ? 'Nenhuma ainda' : 'Na lista abaixo'}
      />
      <MetricItem
        label="Git"
        icon={<GitBranchIcon fontSize="inherit" />}
        value={git.value}
        hint={git.hint}
        tone={git.warn ? 'warning' : 'neutral'}
        iconTone={git.warn ? 'warning' : 'info'}
      />
      <MetricItem
        label="Stack"
        icon={<CodeIcon fontSize="inherit" />}
        iconTone="info"
        value={stack.value}
        hint={stack.hint}
      />
    </MetricGrid>
  );
}
