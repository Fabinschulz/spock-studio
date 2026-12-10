import { ProviderLogo, RemoveFromListAction, StatusLabel } from '@/shared/components';
import type { OpenWorkItem } from '@/shared/schema';
import { cn } from '@/shared/utils';
import { FlagIcon, TimeOClockIcon } from '@mariliz/ui-kit';
import { useId } from 'react';

import {
  assigneeLabel,
  daysSinceUpdate,
  initialsOf,
  isHighPriority,
  isStale,
  isUnassigned,
  taskKindOf,
  updatedAgo
} from '../domain/task-insights';
import styles from './task-card.module.scss';
import { taskKindIcon } from './task-kind-tag';

interface TaskCardProps {
  item: OpenWorkItem;
  /** O instante a que a idade da tarefa se refere; vem de cima para a lista inteira concordar. */
  now: Date;
  selected: boolean;
  onSelect: (item: OpenWorkItem) => void;
  /** Tira a tarefa só desta lista; ela continua no Jira ou no GitHub. */
  onRemove: (item: OpenWorkItem) => void;
}

/**
 * Uma tarefa já sincronizada, num cartão: o ícone do tipo, a chave e o título, o estado, e embaixo o que ajuda a
 * escolher (tipo, prioridade, responsável, idade), cada um com seu ícone e sempre com texto. Escolher o cartão só o
 * seleciona; os demais dados e a ação principal ficam na prévia. Ícone e cor reforçam o texto, nunca o substituem.
 */
export function TaskCard({ item, now, selected, onSelect, onRemove }: TaskCardProps) {
  const detailsId = useId();
  const kind = taskKindOf(item);
  const days = daysSinceUpdate(item, now);
  const label = `${item.key}: ${item.title}`;

  return (
    <li className={cn(styles.card, styles[kind], selected && styles.selected)}>
      <button
        type="button"
        className={styles.main}
        aria-label={`Selecionar a tarefa ${label}`}
        aria-describedby={detailsId}
        aria-current={selected ? 'true' : undefined}
        onClick={() => onSelect(item)}
      >
        <span className={styles.kindIcon} aria-hidden="true">
          {taskKindIcon(kind)}
        </span>
        <span className={styles.body}>
          <span className={styles.head}>
            <span className={styles.key}>
              <ProviderLogo provider={item.source} size="sm" />
              {item.key}
            </span>
            <StatusLabel tone={item.statusCategory === 'inProgress' ? 'info' : 'neutral'}>{item.status}</StatusLabel>
          </span>
          <span className={styles.title}>{item.title}</span>
          <span id={detailsId} className={styles.facts}>
            <span className={cn(styles.fact, styles.type)}>{item.type}</span>{' '}
            {item.priority ? (
              <span className={cn(styles.fact, isHighPriority(item) && styles.attention)}>
                <span className={styles.factIcon} aria-hidden="true">
                  <FlagIcon fontSize="inherit" />
                </span>
                <span className="visually-hidden">Prioridade</span> {item.priority}
              </span>
            ) : null}{' '}
            <span className={cn(styles.fact, isUnassigned(item) && styles.muted)}>
              <span className={styles.avatar} aria-hidden="true">
                {initialsOf(item)}
              </span>
              {assigneeLabel(item)}
            </span>{' '}
            {days !== null ? (
              <span className={cn(styles.fact, isStale(item, now) && styles.attention)}>
                <span className={styles.factIcon} aria-hidden="true">
                  <TimeOClockIcon fontSize="inherit" />
                </span>
                {updatedAgo(days)}
              </span>
            ) : null}
          </span>
        </span>
      </button>
      <span className={styles.actions}>
        <RemoveFromListAction itemLabel={label} onRemove={() => onRemove(item)} />
      </span>
    </li>
  );
}
