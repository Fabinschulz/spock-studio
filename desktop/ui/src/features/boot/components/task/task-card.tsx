import { AppIcon, ProviderLogo, RemoveFromListAction, StatusLabel } from '@/shared/components';
import type { OpenWorkItem } from '@/shared/schema';
import { cn } from '@/shared/utils';
import { Button, Checkbox } from '@mariliz/ui-kit';
import { useId } from 'react';

import { providerLabel } from '../../domain/boot-labels';
import type { TaskSignal } from '../../domain/task-signals';
import {
  assigneeLabel,
  daysSinceUpdate,
  initialsOf,
  isHighPriority,
  isStale,
  isUnassigned,
  taskKindOf,
  updatedAgo
} from '../../domain/task-insights';
import styles from './task-card.module.scss';
import { taskKindIcon } from './task-kind-tag';

interface TaskCardProps {
  item: OpenWorkItem;
  /** O instante a que a idade da tarefa se refere; vem de cima para a lista inteira concordar. */
  now: Date;
  /** A tarefa está aberta na prévia (não é a marca para o plano). */
  selected: boolean;
  onSelect: (item: OpenWorkItem) => void;
  /** A tarefa está marcada para o plano. */
  checked: boolean;
  onToggle: (item: OpenWorkItem) => void;
  /** O que o Spock já sabe dela; vazio quando não há registro de nada. */
  signals: readonly TaskSignal[];
  /** Tira a tarefa só desta lista; ela continua no Jira ou no GitHub. */
  onRemove: (item: OpenWorkItem) => void;
}

/**
 * Uma tarefa já sincronizada, num cartão: o ícone do tipo, a chave e o título, o estado, e embaixo o que ajuda a
 * escolher (tipo, prioridade, responsável, idade), cada um com seu ícone e sempre com texto. Abrir o cartão só mostra a
 * prévia; marcar a caixa é o que a coloca no plano, e uma coisa não muda a outra. Ícone e cor reforçam o texto, nunca o substituem.
 */
export function TaskCard({ item, now, selected, onSelect, checked, onToggle, signals, onRemove }: TaskCardProps) {
  const detailsId = useId();
  const kind = taskKindOf(item);
  const days = daysSinceUpdate(item, now);
  const label = `${item.key}: ${item.title}`;

  return (
    <li className={cn(styles.card, styles[kind], selected && styles.selected, checked && styles.checked)}>
      <span className={styles.check}>
        <Checkbox
          size="small"
          checked={checked}
          onChange={() => onToggle(item)}
          slotProps={{ input: { 'aria-label': `Marcar a tarefa ${label} para o plano` } }}
        />
      </span>
      <Button
        variant="text"
        color="inherit"
        className={styles.main}
        aria-label={`Ver a tarefa ${label}`}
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
              <span className="visually-hidden">{providerLabel(item.source)}:</span>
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
                  <AppIcon name="priority" size="inherit" />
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
                  <AppIcon name="time" size="inherit" />
                </span>
                {updatedAgo(days)}
              </span>
            ) : null}
          </span>
          {signals.length > 0 ? (
            <span className={styles.signals}>
              {signals.map((signal) => (
                <StatusLabel key={signal.id} tone={signal.tone}>
                  {signal.label}
                </StatusLabel>
              ))}
            </span>
          ) : null}
        </span>
      </Button>
      <span className={styles.actions}>
        <RemoveFromListAction itemLabel={label} onRemove={() => onRemove(item)} />
      </span>
    </li>
  );
}
