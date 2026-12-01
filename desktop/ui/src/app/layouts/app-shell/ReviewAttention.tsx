import { awaitingRunsLabel } from '@/features/review-center';
import { pathTo } from '@/shared/routing';
import { cn } from '@/shared/utils';
import { SeverityWarningIcon } from '@mariliz/ui-kit';
import { Link } from 'react-router';

import styles from './AppShell.module.scss';

/** Só existe quando há o que decidir: a barra de status não repete "tudo em dia" o tempo todo. */
export function ReviewAttention({ count }: { count: number }) {
  if (count < 1) return null;
  return (
    <Link to={pathTo('review')} className={cn(styles.statusButton, styles.statusAttention)}>
      <SeverityWarningIcon fontSize="inherit" aria-hidden="true" />
      {awaitingRunsLabel(count)}
    </Link>
  );
}
