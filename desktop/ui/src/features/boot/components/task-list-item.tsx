import { IconAction, ProviderLogo, RecentListItem, RemoveFromListAction, StatusLabel } from '@/shared/components';
import { openExternalLink } from '@/shared/api';
import type { OpenWorkItem } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { ArrowDownIcon, ArrowRightIcon, ArrowUpIcon, Button } from '@mariliz/ui-kit';
import { useId, useState } from 'react';

import {
  daysSinceUpdate,
  isHighPriority,
  isStale,
  STALE_AFTER_DAYS,
  taskKindOf,
  updatedAgo
} from '../domain/task-insights';
import styles from './task-list-item.module.scss';
import { TaskKindTag } from './task-kind-tag';

export const PROVIDER_LABEL: Record<string, string> = { jira: 'Jira', github: 'GitHub' };

interface TaskListItemProps {
  item: OpenWorkItem;
  /** O instante a que a idade da tarefa se refere; vem de cima para a lista inteira concordar. */
  now: Date;
  /** A pessoa escolheu a tarefa: quem chama abre o pedido de engenharia com ela. */
  onPick: (item: OpenWorkItem) => void;
  /** Tira a tarefa só desta lista; ela continua no Jira ou no GitHub. */
  onRemove: (item: OpenWorkItem) => void;
}

/**
 * Uma tarefa já sincronizada, numa linha: fonte, chave e título, e embaixo o tipo em destaque, a prioridade e a idade. O
 * estado vai em texto discreto. A descrição e os demais dados ficam atrás do botão de detalhes, para a lista não virar um
 * texto corrido. O bug ganha uma marca na borda, além do ícone e do texto, para se achar de relance.
 */
export function TaskListItem({ item, now, onPick, onRemove }: TaskListItemProps) {
  const detailsId = useId();
  const [open, setOpen] = useState(false);
  const provider = PROVIDER_LABEL[item.source] ?? item.source;
  const kind = taskKindOf(item);
  const days = daysSinceUpdate(item, now);
  const stale = isStale(item, now);
  const meta = (
    <>
      <TaskKindTag kind={kind} label={item.type} />
      {' · '}
      {provider}
      {item.priority ? (
        <>
          {' · '}
          <span className={isHighPriority(item) ? styles.highPriority : undefined}>Prioridade {item.priority}</span>
        </>
      ) : null}
      {days !== null ? (
        <>
          {' · '}
          <span className={stale ? styles.stale : undefined}>{updatedAgo(days)}</span>
        </>
      ) : null}
    </>
  );
  const label = `${item.key}: ${item.title}`;

  return (
    <RecentListItem
      className={kind === 'bug' ? styles.bug : undefined}
      icon={<ProviderLogo provider={item.source} size="sm" />}
      title={`${item.key} · ${item.title}`}
      meta={meta}
      status={
        <>
          <StatusLabel tone={item.statusCategory === 'inProgress' ? 'info' : 'neutral'}>{item.status}</StatusLabel>
          <span className={styles.act} aria-hidden="true">
            Atuar
            <ArrowRightIcon fontSize="inherit" />
          </span>
        </>
      }
      openLabel={`Atuar na tarefa ${label}`}
      onOpen={() => onPick(item)}
      actions={
        <>
          <IconAction
            label={open ? `Ocultar detalhes de ${item.key}` : `Ver detalhes de ${item.key}`}
            aria-expanded={open}
            aria-controls={detailsId}
            onClick={() => setOpen((current) => !current)}
          >
            {open ? <ArrowUpIcon fontSize="small" /> : <ArrowDownIcon fontSize="small" />}
          </IconAction>
          <RemoveFromListAction itemLabel={label} onRemove={() => onRemove(item)} />
        </>
      }
    >
      <div id={detailsId} hidden={!open}>
        {open ? (
          <dl className={styles.details}>
            <div>
              <dt>Título</dt>
              <dd>{item.title}</dd>
            </div>
            <div>
              <dt>Tipo</dt>
              <dd>
                <TaskKindTag kind={kind} label={item.type} />
              </dd>
            </div>
            <div>
              <dt>Prioridade</dt>
              <dd>{item.priority ?? 'Sem prioridade'}</dd>
            </div>
            <div>
              <dt>Situação</dt>
              <dd>{item.status}</dd>
            </div>
            <div>
              <dt>Responsável</dt>
              <dd>{item.assignees.length > 0 ? item.assignees.join(', ') : 'Sem responsável'}</dd>
            </div>
            <div>
              <dt>Atualizada</dt>
              <dd>
                {formatEngineDate(item.updatedAt)}
                {days !== null ? ` (${updatedAgo(days)})` : ''}
                {stale ? `: sem mudança há ${STALE_AFTER_DAYS} dias ou mais` : ''}
              </dd>
            </div>
          </dl>
        ) : null}
        {open && item.url ? (
          <div className={styles.link}>
            <Button
              variant="text"
              size="small"
              onClick={() => void openExternalLink(item.url)}
              aria-label={`Abrir ${item.key} no ${provider}`}
            >
              Abrir no {provider}
            </Button>
          </div>
        ) : null}
      </div>
    </RecentListItem>
  );
}
