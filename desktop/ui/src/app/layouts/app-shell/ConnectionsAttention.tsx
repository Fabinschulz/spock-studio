import { attentionLabel } from '@/features/connections-hub';
import { pathTo } from '@/shared/routing';
import { cn } from '@/shared/utils';
import { SeverityWarningIcon } from '@mariliz/ui-kit';
import { Link } from 'react-router';

import styles from './AppShell.module.scss';

/** Só existe quando há o que fazer: uma barra de status que repete "tudo bem" o tempo todo vira ruído. */
export function ConnectionsAttention({ count }: { count: number }) {
  if (count < 1) return null;
  return (
    <Link to={pathTo('connections')} className={cn(styles.statusButton, styles.statusAttention)}>
      <SeverityWarningIcon fontSize="inherit" aria-hidden="true" />
      {attentionLabel(count)}
    </Link>
  );
}
