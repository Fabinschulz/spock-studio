import { AppIcon } from '@/shared/components';
import { attentionLabel } from '@/features/connections-hub';
import { pathTo } from '@/shared/routing';
import { cn } from '@/shared/utils';

import { Link } from 'react-router';

import styles from './AppShell.module.scss';

/** Só existe quando há o que fazer: uma barra de status que repete "tudo bem" o tempo todo vira ruído. */
export function ConnectionsAttention({ count }: { count: number }) {
  if (count < 1) return null;
  return (
    <Link to={pathTo('connections')} className={cn(styles.statusButton, styles.statusAttention)}>
      <AppIcon name="warning" size="inherit" />
      {attentionLabel(count)}
    </Link>
  );
}
