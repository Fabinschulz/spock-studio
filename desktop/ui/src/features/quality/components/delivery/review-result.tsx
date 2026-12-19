import { InlineNotice, StatusChip, SurfaceCard } from '@/shared/components';
import type { ReviewFinding, ReviewView } from '@/shared/schema';
import type { Tone } from '@mariliz/ui-kit';

import { formatReviewDuration, priorityFindings, reviewDurationMs } from '../../domain/review-metrics';
import styles from '../../review-dashboard.module.scss';
import { SEVERITY } from '../findings/finding-list';

const PRIORITY_LIMIT = 3;

type Presentation = { tone: Tone; label: string };

/** Onde a entrega está: a assinatura da pessoa vale sobre tudo; sem ela, o que ainda bloqueia e se a revisão chegou ao fim. */
function deliveryState({ status, review }: ReviewView): Presentation {
  if (status.delivery) {
    return status.delivery.decision === 'approved'
      ? { tone: 'success', label: 'Aprovada por você' }
      : { tone: 'warning', label: 'Recusada por você' };
  }
  if (review.verdict === 'not_run' || review.verdict === 'inconclusive') {
    return { tone: 'neutral', label: 'Sem veredito para decidir' };
  }
  if (status.openBlocking > 0) return { tone: 'danger', label: 'Bloqueada' };
  return { tone: 'info', label: 'Aguardando a sua decisão' };
}

const where = (finding: ReviewFinding) =>
  finding.startLine === null ? finding.path : `${finding.path}:${finding.startLine}`;

/** O resultado geral num só lugar: o veredito do motor, o que a entrega ainda pede e o que corrigir primeiro. */
export function ReviewResult({ view, verdict, reason }: { view: ReviewView; verdict: Presentation; reason: string }) {
  const { status, review } = view;
  const delivery = deliveryState(view);
  const duration = reviewDurationMs(review);
  const priority = priorityFindings(view, PRIORITY_LIMIT);

  return (
    <SurfaceCard as="section" tone="raised" aria-label="Resultado geral" className={styles.result}>
      <InlineNotice tone={verdict.tone === 'neutral' ? 'info' : verdict.tone} title={verdict.label}>
        {reason}
      </InlineNotice>

      <dl className={styles.facts}>
        <div>
          <dt>Entrega</dt>
          <dd>
            <StatusChip tone={delivery.tone}>{delivery.label}</StatusChip>
          </dd>
        </div>
        <div>
          <dt>Bloqueiam, em aberto</dt>
          <dd>{status.openBlocking}</dd>
        </div>
        <div>
          <dt>A conferir, em aberto</dt>
          <dd>{status.openNeedsCheck}</dd>
        </div>
        <div>
          <dt>Duração da revisão</dt>
          <dd>{duration === null ? 'Indisponível' : formatReviewDuration(duration)}</dd>
        </div>
      </dl>

      {priority.length > 0 ? (
        <div className={styles.priority}>
          <h2>Corrigir primeiro</h2>
          <ol aria-label="Achados prioritários">
            {priority.map((finding) => (
              <li key={finding.id}>
                <StatusChip tone={SEVERITY[finding.severity].tone}>{SEVERITY[finding.severity].label}</StatusChip>
                <span>{finding.title}</span>
                <span className={styles.where}>{where(finding)}</span>
              </li>
            ))}
          </ol>
        </div>
      ) : null}
    </SurfaceCard>
  );
}
