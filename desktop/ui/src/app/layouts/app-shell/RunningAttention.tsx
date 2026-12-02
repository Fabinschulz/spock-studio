import { pathTo } from '@/shared/routing';
import { cn } from '@/shared/utils';
import { HourglassIcon } from '@mariliz/ui-kit';
import { Link } from 'react-router';

import styles from './AppShell.module.scss';

function runningLabel(count: number): string {
  return count === 1 ? '1 execução em andamento' : `${count} execuções em andamento`;
}

/** Só existe quando algo está rodando: a barra de status não inventa um "tudo parado" permanente. */
export function RunningAttention({ count }: { count: number }) {
  if (count < 1) return null;
  return (
    <Link to={pathTo('runs')} className={cn(styles.statusButton, styles.statusAttention)}>
      <HourglassIcon fontSize="inherit" aria-hidden="true" />
      {runningLabel(count)}
    </Link>
  );
}
