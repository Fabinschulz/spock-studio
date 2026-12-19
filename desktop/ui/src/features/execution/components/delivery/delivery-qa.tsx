import { QaHandoffCard, QaOfferCard, type QaPrefill } from '@/features/qa-handoff';
import type { EngineClient } from '@/shared/api';
import type { TaskPullRequest } from '@/shared/schema';

/** Com o PR aberto, a passagem para o QA vira uma oferta que depende do perfil de uso; sem PR, segue o cartão do detalhe. */
export function DeliveryQa({
  client,
  projectId,
  branch,
  pullRequest,
  onOpenQa
}: {
  client: EngineClient;
  projectId: string;
  branch: string;
  pullRequest: TaskPullRequest | null;
  onOpenQa: (prefill: QaPrefill) => void;
}) {
  return pullRequest ? (
    <QaOfferCard client={client} projectId={projectId} branch={branch} pullRequest={pullRequest} onOpenQa={onOpenQa} />
  ) : (
    <QaHandoffCard client={client} projectId={projectId} branch={branch} onOpenQa={onOpenQa} />
  );
}
