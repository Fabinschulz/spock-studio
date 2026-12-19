import { PageSection } from '@/shared/components/ui';
import type { WorkflowSnapshot } from '@/shared/schema';

import type { EventTimeline as EventTimelineModel } from '../../domain/event-timeline';
import type { ExecutionLayout } from '../../domain/execution-layout';
import type { StageView } from '../../domain/run-workspace';
import { UsageSection } from '../result/result-sections';
import { AgentLedger } from './agent-ledger';
import { EventTimeline } from './event-timeline';

type Usage = NonNullable<NonNullable<WorkflowSnapshot['result']>['usage']>;

/** O que só interessa a quem quer investigar: as etapas (depois de prontas), o que o motor narrou e o uso do modelo. */
export function DetailsTab({
  layout,
  stages,
  stateLabel,
  timeline,
  usage
}: {
  layout: ExecutionLayout;
  stages: readonly StageView[];
  stateLabel: string;
  timeline: EventTimelineModel;
  usage: Usage | undefined;
}) {
  return (
    <>
      {stages.length > 0 && !layout.liveLedger ? (
        <PageSection title={`Etapas (${stages.length})`}>
          <AgentLedger stages={stages} outcome={stateLabel} phase={layout.ledgerPhase} />
        </PageSection>
      ) : null}
      {timeline.count > 0 ? (
        <PageSection title={`O que aconteceu (${timeline.count})`}>
          <EventTimeline timeline={timeline} />
        </PageSection>
      ) : null}
      {layout.showUsage && usage ? (
        <PageSection title="Uso do modelo">
          <UsageSection usage={usage} />
        </PageSection>
      ) : null}
    </>
  );
}
