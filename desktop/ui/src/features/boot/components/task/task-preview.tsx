import { Disclosure, StatusLabel } from '@/shared/components';
import { openExternalLink } from '@/shared/api';
import type { OpenWorkItem } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useId, type ReactNode } from 'react';

import { providerLabel } from '../../domain/boot-labels';
import type { TaskSignal } from '../../domain/task-signals';
import {
  assigneeLabel,
  daysSinceUpdate,
  isStale,
  STALE_AFTER_DAYS,
  taskKindOf,
  updatedAgo
} from '../../domain/task-insights';
import styles from './task-preview.module.scss';
import { TaskKindTag } from './task-kind-tag';

interface TaskPreviewProps {
  item: OpenWorkItem;
  now: Date;
  /** O que o Spock já sabe da tarefa; vazio quando não há registro. */
  signals: readonly TaskSignal[];
  /** A pessoa quer atuar nesta tarefa: quem chama abre o pedido de engenharia com ela. */
  onPick: () => void;
  /** Painéis de outras frentes (por exemplo, os anexos lidos), logo depois da descrição; a prévia não sabe o que são. */
  extras?: ReactNode;
}

/** A tarefa escolhida por inteiro, o que acontece a seguir e o botão que faz acontecer. Selecionar não altera o provedor. */
export function TaskPreview({ item, now, signals, onPick, extras }: TaskPreviewProps) {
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
        {item.parentKey ? (
          <div>
            <dt>Pai</dt>
            <dd>{item.parentKey}</dd>
          </div>
        ) : null}
        {item.components?.length ? (
          <div>
            <dt>Componentes</dt>
            <dd>{item.components.join(', ')}</dd>
          </div>
        ) : null}
        {item.labels?.length ? (
          <div>
            <dt>Rótulos</dt>
            <dd>{item.labels.join(', ')}</dd>
          </div>
        ) : null}
        {item.subtasks?.length ? (
          <div>
            <dt>Subtarefas</dt>
            <dd>{item.subtasks.join(', ')}</dd>
          </div>
        ) : null}
      </dl>

      {signals.length > 0 ? (
        <ul className={styles.signals} aria-label="O que o Spock já sabe desta tarefa">
          {signals.map((signal) => (
            <li key={signal.id}>
              <StatusLabel tone={signal.tone}>{signal.label}</StatusLabel>
            </li>
          ))}
        </ul>
      ) : null}

      {item.links?.length ? (
        <section aria-label="Vínculos">
          <p className={styles.sectionTitle}>Vínculos</p>
          <ul className={styles.links}>
            {item.links.map((link) => (
              <li key={`${link.type}-${link.direction}-${link.key}`}>
                {link.relation} <strong>{link.key}</strong>
                {link.title ? `: ${link.title}` : ''}
                {link.status ? ` (${link.status})` : ''}
              </li>
            ))}
          </ul>
        </section>
      ) : null}

      {item.description ? (
        <Disclosure summary="Descrição">
          <p className={styles.description}>{item.description}</p>
        </Disclosure>
      ) : null}

      {extras}

      {item.pullRequest ? (
        <Button
          variant="text"
          size="small"
          className={styles.link}
          onClick={() => void openExternalLink(item.pullRequest?.url ?? '')}
          aria-label={`Abrir o PR ${item.pullRequest.number} de ${item.key}`}
        >
          Abrir o PR #{item.pullRequest.number}
        </Button>
      ) : null}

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
