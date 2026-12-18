import { DeliveryDecisionPanel } from '@/features/delivery-decision';

import type { StageContentProps } from './types';

/** O painel de decisão que já existia: ele mesmo lembra que aprovar a avaliação do Spock não é aprovar o PR nem fazer o merge. */
export function DeliveryContent({ client, projectId, snapshot, onChanged, decisionsInCard }: StageContentProps) {
  return (
    <DeliveryDecisionPanel
      client={client}
      projectId={projectId}
      taskKey={snapshot.result.task.key}
      onChanged={onChanged}
      decisionsInCard={decisionsInCard}
    />
  );
}
