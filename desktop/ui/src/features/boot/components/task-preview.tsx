import { StatusLabel } from '@/shared/components';
import { openExternalLink } from '@/shared/api';
import type { OpenWorkItem } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useId } from 'react';

import { providerLabel } from '../domain/boot-labels';
import {
  assigneeLabel,
  daysSinceUpdate,
  isStale,
  STALE_AFTER_DAYS,
  taskKindOf,
  updatedAgo
} from '../domain/task-insights';
import styles from './task-preview.module.scss';
import { TaskKindTag } from './task-kind-tag';

interface TaskPreviewProps {
  item: OpenWorkItem;
  now: Date;
  /** A pessoa quer atuar nesta tarefa: quem chama abre o pedido de engenharia com ela. */
  onPick: () => void;
}

/** A tarefa escolhida por inteiro, o que acontece a seguir e o botão que faz acontecer. Selecionar não altera o provedor. */
export function TaskPreview({ item, now, onPick }: TaskPreviewProps) {
  const nextId = useId();
  const provider = providerLabel(item.source);
  const days = daysSinceUpdate(item, now);

  return (
    <div className={styles.preview}>
      <header className={styles.header}>
        <TaskKindTag kind={taskKindOf(item)} label={item.type} />
        <p className={styles.key}>{item.key}</p>
        <p className={styles.title}>{item.title}</p>
      </header>

      <dl className={styles.details}>
        <div>
          <dt>Situação</dt>
          <dd>
            <StatusLabel tone={item.statusCategory === 'inProgress' ? 'info' : 'neutral'}>{item.status}</StatusLabel>
          </dd>
        </div>
        <div>
          <dt>Prioridade</dt>
          <dd>{item.priority ?? 'Sem prioridade'}</dd>
        </div>
        <div>
          <dt>Responsável</dt>
          <dd>{assigneeLabel(item)}</dd>
        </div>
        <div>
          <dt>Origem</dt>
          <dd>{provider}</dd>
        </div>
        <div>
          <dt>Atualizada</dt>
          <dd>
            {formatEngineDate(item.updatedAt)}
            {days !== null ? ` (${updatedAgo(days)})` : ''}
            {isStale(item, now) ? `: sem mudança há ${STALE_AFTER_DAYS} dias ou mais` : ''}
          </dd>
        </div>
      </dl>

      {item.url ? (
        <Button
          variant="text"
          size="small"
          className={styles.link}
          onClick={() => void openExternalLink(item.url)}
          aria-label={`Abrir ${item.key} no ${provider}`}
        >
          Abrir no {provider}
        </Button>
      ) : null}

      <section className={styles.next} aria-labelledby={nextId}>
        <p id={nextId} className={styles.nextTitle}>
          Próxima etapa
        </p>
        <p className={styles.nextText}>
          O Spock abre o pedido de engenharia com {item.key} já preenchido e reúne o contexto do projeto em volta dela.
          Nada muda no {provider}.
        </p>
        <Button variant="contained" fullWidth onClick={onPick}>
          Abrir pedido com esta tarefa
        </Button>
      </section>
    </div>
  );
}
