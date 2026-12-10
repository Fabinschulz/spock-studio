import { Skeleton } from '@/shared/components';

import styles from '../review-dashboard.module.scss';

/** O formato do painel enquanto a revisão roda: o texto de quem espera vem do LoadingState, ao lado. */
export function ReviewSkeleton() {
  return (
    <div className={styles.skeleton} aria-hidden="true">
      <Skeleton height="6rem" />
      <div className={styles.skeletonRow}>
        {Array.from({ length: 4 }, (_, index) => (
          <Skeleton key={index} height="4.5rem" delay={index} />
        ))}
      </div>
      <div className={styles.skeletonRow}>
        <Skeleton height="12rem" />
        <Skeleton height="12rem" delay={2} />
      </div>
    </div>
  );
}
