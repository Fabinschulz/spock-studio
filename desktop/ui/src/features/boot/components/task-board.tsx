import { InlineNotice, SplitView } from '@/shared/components';
import type { OpenWorkItem } from '@/shared/schema';
import { useRef, useState } from 'react';

import { groupOpenItems, taskGroupOf, taskKeyOf } from '../domain/open-items';
import { facetsOf, matchesFilters } from '../domain/task-filters';
import { sortForDecision, summarizeTasks } from '../domain/task-insights';
import { useTaskFilters } from '../hooks/use-task-filters';
import { NoMatchingTasks } from './task-empty-states';
import { TaskInsights } from './task-insights';
import { TaskListItem } from './task-list-item';
import { TaskPreview } from './task-preview';
import { TaskToolbar } from './task-toolbar';
import styles from './task-board.module.scss';

/** Largura do conteúdo (em rem) a partir da qual lista e prévia ficam lado a lado; abaixo dela a prévia vira gaveta. */
const SPLIT_AT = 52;

interface TaskBoardProps {
  items: OpenWorkItem[];
  limitations: string[];
  now: Date;
  onPick: (item: OpenWorkItem) => void;
  onRemove: (item: OpenWorkItem) => void;
}

/** Resumo, busca e filtros em cima; embaixo a lista por situação e, ao lado, a prévia da tarefa escolhida. */
export function TaskBoard({ items, limitations, now, onPick, onRemove }: TaskBoardProps) {
  const { filters, update, clear } = useTaskFilters();
  const [selectedKey, setSelectedKey] = useState<string | null>(null);
  const listRef = useRef<HTMLDivElement>(null);

  // A situação não entra nos números dos chips: cada um mostra quanto sobraria ao escolhê-lo.
  const pool = items.filter((item) => matchesFilters(item, { ...filters, status: null }, now));
  const matching = sortForDecision(items.filter((item) => matchesFilters(item, filters, now)));
  const groups = groupOpenItems(matching);
  const statuses = groupOpenItems(items).map(({ id }) => ({
    id,
    count: pool.filter((item) => taskGroupOf(item) === id).length
  }));
  const summary = summarizeTasks(items, now);
  const selected = items.find((item) => taskKeyOf(item) === selectedKey) ?? null;

  const closePreview = () => {
    // O foco volta para a linha que abriu a prévia, antes que ela saia da tela.
    listRef.current?.querySelector<HTMLElement>('[aria-current="true"]')?.focus();
    setSelectedKey(null);
  };

  return (
    <>
      {limitations.length > 0 ? (
        <InlineNotice tone="warning">
          <ul className={styles.notes}>
            {limitations.map((limitation) => (
              <li key={limitation}>{limitation}</li>
            ))}
          </ul>
        </InlineNotice>
      ) : null}
      <TaskInsights summary={summary} filters={filters} onFilter={update} />
      <TaskToolbar
        filters={filters}
        statuses={statuses}
        kinds={summary.kinds}
        facets={facetsOf(items)}
        shown={matching.length}
        total={items.length}
        onFilter={update}
        onClear={clear}
      />
      <SplitView
        title="Prévia da tarefa"
        splitAt={SPLIT_AT}
        onClose={closePreview}
        detail={selected ? <TaskPreview item={selected} now={now} onPick={() => onPick(selected)} /> : null}
      >
        <div ref={listRef} className={styles.list}>
          {selected ? null : <p className={styles.hint}>Selecione uma tarefa para ver a prévia e abrir o pedido.</p>}
          {groups.length === 0 ? <NoMatchingTasks total={items.length} onClear={clear} /> : null}
          {groups.map((group) => (
            <div key={group.id} className={styles.group}>
              <h4 className={styles.groupTitle}>
                {group.label} <span className={styles.count}>{group.items.length}</span>
              </h4>
              <ul className={styles.items} aria-label={`Tarefas abertas do projeto: ${group.label}`}>
                {group.items.map((item) => (
                  <TaskListItem
                    key={taskKeyOf(item)}
                    item={item}
                    now={now}
                    selected={taskKeyOf(item) === selectedKey}
                    onSelect={(picked) => setSelectedKey(taskKeyOf(picked))}
                    onRemove={onRemove}
                  />
                ))}
              </ul>
            </div>
          ))}
        </div>
      </SplitView>
    </>
  );
}
