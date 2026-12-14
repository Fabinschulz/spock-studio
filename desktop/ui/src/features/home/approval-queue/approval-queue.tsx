import { runReviewItems } from '@/features/review-center/domain/review-items';
import { pathTo } from '@/shared/routing';
import type { RunItem } from '@/shared/schema';
import { StatusChip } from '@/shared/components';
import { useId } from 'react';
import { Link } from 'react-router';

import styles from './approval-queue.module.scss';

const MAX_VISIBLE = 3;

const WAITING_STATES = new Set(['awaiting_approval', 'requires_intervention']);

interface ApprovalQueueProps {
  tasks: readonly RunItem[];
}

/** Só execuções que esperam a pessoa; planos de modernização e IaC ficam na tela Para revisar. */
export function ApprovalQueue({ tasks }: ApprovalQueueProps) {
  const titleId = useId();
  const items = runReviewItems(tasks.filter((run) => WAITING_STATES.has(run.state)));
  if (items.length === 0) return null;

  const visible = items.slice(0, MAX_VISIBLE);
  const pending = items.length;

  return (
    <section className={styles.section} aria-labelledby={titleId}>
      <div className={styles.header}>
        <div className={styles.heading}>
          <h2 id={titleId} className={styles.title}>
            Fila de aprovação
          </h2>
          <StatusChip tone={pending > 0 ? 'warning' : 'neutral'}>
            {pending} {pending === 1 ? 'pendente' : 'pendentes'}
          </StatusChip>
        </div>
        <Link to={pathTo('review')} className={styles.all}>
          Ver tudo
        </Link>
      </div>
      <ul className={styles.list}>
        {visible.map((item) => (
          <li key={item.id} className={styles.row} data-urgent={item.urgent || undefined}>
            <div className={styles.copy}>
              <p className={styles.itemTitle}>{item.title}</p>
              <p className={styles.meta}>
                {item.projectName} · {item.note}
              </p>
              {item.urgent ? (
                <StatusChip tone="warning">Precisa de decisão</StatusChip>
              ) : (
                <StatusChip tone="neutral">Espera aprovação</StatusChip>
              )}
            </div>
            <Link to={item.href} className={styles.review}>
              Revisar
            </Link>
          </li>
        ))}
      </ul>
    </section>
  );
}