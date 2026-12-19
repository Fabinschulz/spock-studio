import { RefreshButton } from '@/shared/components/ui/molecules';
import { StatusLabel } from '@/shared/components';
import type { ProjectOpenItems } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';

import type { TaskRefresh } from '../../hooks/use-task-refresh';
import styles from './task-picker-header.module.scss';

interface TaskPickerHeaderProps {
  titleId: string;
  /** Nulo enquanto a lista carrega ou quando a consulta falhou. */
  feed: ProjectOpenItems | null;
  /** Quantas tarefas a lista mostra, já sem as que a pessoa removeu dela. */
  shown: number;
  /** A idade real dos dados e o estado da sincronização com a fonte. */
  refresh: TaskRefresh;
  /** Pede mais tarefas além das mais recentes; ausente quando o motor não entrega mais do que já veio. */
  onLoadMore?: () => void;
}

/**
 * `feed.generatedAt` é a hora em que o motor montou a resposta, não a de quando o Jira foi lido: dizer "atualizado" com ela
 * mostrava "agora" para uma lista de semanas. A data que vale é a da última sincronização das fontes.
 */
function freshness(feed: ProjectOpenItems, { phase, syncedAt, sourceLabel }: TaskRefresh) {
  const when = syncedAt ? formatEngineDate(syncedAt) : null;
  if (phase === 'syncing') return { tone: 'info' as const, text: `Atualizando com ${sourceLabel || 'a fonte'}…` };
  if (phase === 'failed')
    return {
      tone: 'warning' as const,
      text: `Não foi possível atualizar com ${sourceLabel || 'a fonte'}${when ? `; a lista mostra a leitura de ${when}` : ''}`
    };
  if (!feed.complete)
    return {
      tone: 'warning' as const,
      text: `Sincronização incompleta, a lista pode estar atrasada${when ? ` (${when})` : ''}`
    };
  return when ? { tone: 'success' as const, text: `Sincronizado ${when}` } : null;
}

export function TaskPickerHeader({ titleId, feed, shown, refresh, onLoadMore }: TaskPickerHeaderProps) {
  const state = feed ? freshness(feed, refresh) : null;
  return (
    <header className={styles.header}>
      <div className={styles.text}>
        <h3 id={titleId} className={styles.title}>
          Tarefas do projeto
        </h3>
        <p className={styles.description}>
          Marque uma tarefa para o Spock preparar o pedido de engenharia, ou várias para planejar o conjunto.
        </p>
      </div>
      {feed ? (
        <div className={styles.status}>
          <span>{shown === 1 ? '1 tarefa aberta' : `${shown} tarefas abertas`}</span>
          {state ? (
            <span role="status">
              <StatusLabel tone={state.tone}>{state.text}</StatusLabel>
            </span>
          ) : null}
          {feed.total > feed.items.length ? (
            <span>
              Mostrando as {feed.items.length} mais recentes de {feed.total}
              {onLoadMore ? null : '; o Spock não traz mais que isso por vez, use os filtros ou o Jira para o resto'}
            </span>
          ) : null}
          {feed.total > feed.items.length && onLoadMore ? (
            <Button variant="text" size="small" onClick={onLoadMore}>
              Carregar mais
            </Button>
          ) : null}
          {refresh.sourceLabel ? (
            <RefreshButton disabled={refresh.phase === 'syncing'} onClick={refresh.refresh} />
          ) : null}
        </div>
      ) : null}
    </header>
  );
}
