import { ThinkingIndicator } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import { cn } from '@/shared/utils';
import { Link } from 'react-router';

import styles from './AppShell.module.scss';

function runningLabel(count: number): string {
  return count === 1 ? '1 execução em andamento' : `${count} execuções em andamento`;
}

/**
 * Presença viva no footer (estilo Cursor mobile): orb + rótulo animado enquanto o Spock trabalha,
 * em vez de um link estático de contagem.
 */
export function RunningAttention({ count }: { count: number }) {
  if (count < 1) return null;
  return (
    <Link
      to={pathTo('runs')}
      className={cn(styles.statusButton, styles.statusAttention, styles.statusPresence)}
      aria-label={runningLabel(count)}
    >
      <ThinkingIndicator
        density="compact"
        phase="working"
        label={count === 1 ? 'Agente em execução' : `${count} agentes em execução`}
      />
    </Link>
  );
}
