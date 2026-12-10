import { ProviderLogo, RecentListItem, RemoveFromListAction, StatusLabel } from '@/shared/components';
import type { OpenWorkItem } from '@/shared/schema';
import { cn } from '@/shared/utils';
import { Fragment, type ReactNode } from 'react';

import { providerLabel } from '../domain/boot-labels';
import {
  assigneeLabel,
  daysSinceUpdate,
  isHighPriority,
  isStale,
  taskKindOf,
  updatedAgo
} from '../domain/task-insights';
import styles from './task-list-item.module.scss';
import { TaskKindTag } from './task-kind-tag';

interface TaskListItemProps {
  item: OpenWorkItem;
  /** O instante a que a idade da tarefa se refere; vem de cima para a lista inteira concordar. */
  now: Date;
  selected: boolean;
  onSelect: (item: OpenWorkItem) => void;
  /** Tira a tarefa só desta lista; ela continua no Jira ou no GitHub. */
  onRemove: (item: OpenWorkItem) => void;
}

/**
 * Uma tarefa já sincronizada, numa linha: chave e título, e embaixo o tipo em destaque, a origem, a prioridade, o
 * responsável e a idade. Escolher a linha só a seleciona; o resto dos dados e a ação principal ficam na prévia. O bug
 * ganha uma marca na borda, além do ícone e do texto, para se achar de relance.
 */
export function TaskListItem({ item, now, selected, onSelect, onRemove }: TaskListItemProps) {
  const kind = taskKindOf(item);
  const days = daysSinceUpdate(item, now);
  const parts: ReactNode[] = [
    <TaskKindTag kind={kind} label={item.type} />,
    providerLabel(item.source),
    item.priority ? (
      <>
        Prioridade <span className={isHighPriority(item) ? styles.attention : undefined}>{item.priority}</span>
      </>
    ) : null,
    assigneeLabel(item),
    days !== null ? <span className={isStale(item, now) ? styles.attention : undefined}>{updatedAgo(days)}</span> : null
  ].filter((part) => part !== null);
  const label = `${item.key}: ${item.title}`;

  return (
    <RecentListItem
      className={cn(kind === 'bug' && styles.bug, selected && styles.selected)}
      icon={<ProviderLogo provider={item.source} size="sm" />}
      title={`${item.key} · ${item.title}`}
      meta={parts.map((part, index) => (
        <Fragment key={index}>
          {index > 0 ? ' · ' : null}
          {part}
        </Fragment>
      ))}
      status={<StatusLabel tone={item.statusCategory === 'inProgress' ? 'info' : 'neutral'}>{item.status}</StatusLabel>}
      openLabel={`Selecionar a tarefa ${label}`}
      current={selected}
      onOpen={() => onSelect(item)}
      actions={<RemoveFromListAction itemLabel={label} onRemove={() => onRemove(item)} />}
    />
  );
}
