import { formatEngineDate } from '@/shared/utils';
import { errorMessage } from '@/shared/api';
import { EmptyState, InlineNotice, LoadingState, StatusChip } from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import type { SyncExecution } from '@/shared/schema';

import { SYNC_STATUS, syncCounts } from '../../domain/labels';
import styles from '../../integrations-page.module.scss';

export function SyncHistory({ load }: { load: () => Promise<SyncExecution[]> }) {
  const history = useAsyncResource(load);

  if (history.status === 'loading') return <LoadingState>Lendo o histórico…</LoadingState>;
  if (history.status === 'error')
    return (
      <InlineNotice tone="danger">{errorMessage(history.error, 'Não foi possível ler o histórico.')}</InlineNotice>
    );
  if (history.value.length === 0)
    return (
      <EmptyState title="Nenhuma sincronização ainda">Rode uma sincronização para ver o histórico aqui.</EmptyState>
    );

  return (
    <ul className={styles.history}>
      {history.value.map((sync) => (
        <li key={sync.id}>
          <StatusChip tone={SYNC_STATUS[sync.status].tone}>{SYNC_STATUS[sync.status].label}</StatusChip>{' '}
          {formatEngineDate(sync.startedAt)} · {sync.incremental ? 'incremental' : 'completa'} · {syncCounts(sync)}
          {sync.error ? <span className={styles.error}> · {sync.error.message}</span> : null}
        </li>
      ))}
    </ul>
  );
}
