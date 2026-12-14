import { EmptyState, InlineNotice, PageSection } from '@/shared/components';
import type { RunUsage } from '@/shared/schema';

import { sharedRunsNote, unrecordedNote } from '../domain/usage-notes';
import { ModelUsageTable } from './model-usage-table';
import { ProjectUsageTable } from './project-usage-table';
import { UsageTotals } from './usage-totals';

/** O que o motor devolveu para o período e o projeto escolhidos. Sem nenhuma execução com chamada de modelo, não há tabela. */
export function UsageReport({ usage }: { usage: RunUsage }) {
  if (usage.totals.runs === 0) return <EmptyState>Nenhum uso de modelo no período.</EmptyState>;

  const unrecorded = unrecordedNote(usage.totals);
  const sharedNote = sharedRunsNote(usage.byProject);

  return (
    <>
      <PageSection title="Ledger do período">
        <UsageTotals totals={usage.totals} costUsd={usage.costUsd} />
        {unrecorded ? <InlineNotice tone="info">{unrecorded}</InlineNotice> : null}
      </PageSection>
      <PageSection title="Por projeto">
        {sharedNote ? <InlineNotice tone="info">{sharedNote}</InlineNotice> : null}
        <ProjectUsageTable byProject={usage.byProject} />
      </PageSection>
      <PageSection title="Por modelo">
        <ModelUsageTable byModel={usage.byModel} />
      </PageSection>
    </>
  );
}
