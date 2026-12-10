import { StatusLabel } from '@/shared/components';
import type { ProjectOpenItems } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';

import styles from './task-picker-header.module.scss';

interface TaskPickerHeaderProps {
  titleId: string;
  /** Nulo enquanto a lista carrega ou quando a consulta falhou. */
  feed: ProjectOpenItems | null;
  /** Quantas tarefas a lista mostra, já sem as que a pessoa removeu dela. */
  shown: number;
}

export function TaskPickerHeader({ titleId, feed, shown }: TaskPickerHeaderProps) {
  return (
    <header className={styles.header}>
      <div className={styles.text}>
        <h3 id={titleId} className={styles.title}>
          Tarefas do projeto
        </h3>
        <p className={styles.description}>Escolha uma tarefa para o Spock preparar o pedido de engenharia.</p>
      </div>
      {feed ? (
        <div className={styles.status}>
          <span>{shown === 1 ? '1 tarefa aberta' : `${shown} tarefas abertas`}</span>
          <StatusLabel tone={feed.complete ? 'success' : 'warning'}>
            {feed.complete
              ? `Atualizado ${formatEngineDate(feed.generatedAt)}`
              : `Sincronização incompleta, a lista pode estar atrasada (${formatEngineDate(feed.generatedAt)})`}
          </StatusLabel>
          {feed.total > feed.items.length ? (
            <span>
              Mostrando as {feed.items.length} mais recentes de {feed.total}
            </span>
          ) : null}
        </div>
      ) : null}
    </header>
  );
}
