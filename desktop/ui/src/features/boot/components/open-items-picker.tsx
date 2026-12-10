import { FilterChip, FilterChipRow, InlineNotice, SkeletonList } from '@/shared/components';
import { useAsyncResource, useHiddenItems, type UndoNotice } from '@/shared/hooks';
import type { OpenWorkItem } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useId, useState } from 'react';

import { groupOpenItems, hiddenTaskId, type TaskGroupId } from '../domain/open-items';
import type { BootApi } from '../service/boot-api';
import { matchesFocus, sortForDecision, summarizeTasks, type TaskFocus } from '../domain/task-insights';
import styles from './open-items-picker.module.scss';
import { TaskInsights } from './task-insights';
import { PROVIDER_LABEL, TaskListItem } from './task-list-item';

const HIDDEN_KEY = 'spock.home.hidden.tasks';

interface OpenItemsPickerProps {
  api: BootApi;
  projectId: string;
  /** A pessoa escolheu a tarefa: quem chama abre o pedido de engenharia com ela. */
  onPick: (item: OpenWorkItem) => void;
  /** Avisa a Home de que a pessoa tirou uma tarefa da lista, com o caminho de volta. */
  onRemoved: (notice: UndoNotice) => void;
}

/**
 * As tarefas abertas que o Spock já sincronizou, uma por linha e agrupadas pelo estado. Escolher uma abre o pedido de
 * engenharia com ela; o Spock não escolhe a tarefa pela pessoa nem chama o Jira para isso.
 *
 * No topo, um resumo por tipo (bugs, funcionalidades, tarefas) e por sinal de atenção (prioridade alta, sem responsável,
 * paradas) que também filtra a lista. Dentro de cada situação, a prioridade mais alta e o bug vêm primeiro.
 *
 * A lixeira só esconde a tarefa desta lista, por projeto: o item no Jira ou no GitHub e os dados recebidos não mudam.
 */
export function OpenItemsPicker({ api, projectId, onPick, onRemoved }: OpenItemsPickerProps) {
  const titleId = useId();
  const load = useCallback(() => api.openItems(projectId), [api, projectId]);
  const feed = useAsyncResource(load);
  const { hidden, hide, restore, restoreAll } = useHiddenItems(HIDDEN_KEY);
  const [filter, setFilter] = useState<TaskGroupId | null>(null);
  const [focus, setFocus] = useState<TaskFocus | null>(null);
  // Um só instante por abertura da lista: a idade das tarefas não muda de uma linha para outra.
  const [now] = useState(() => new Date());

  const mine = (id: string) => id.startsWith(`${projectId}:`);
  const removedCount = [...hidden].filter(mine).length;

  const remove = (item: OpenWorkItem) => {
    const id = hiddenTaskId(projectId, item);
    const saved = hide(id);
    const origin = PROVIDER_LABEL[item.source] ?? item.source;
    onRemoved({
      message: saved
        ? `Tarefa ${item.key} removida da lista. Ela continua no ${origin}.`
        : `Tarefa ${item.key} removida da lista até fechar o aplicativo: não foi possível guardar a escolha.`,
      undo: () => restore(id)
    });
  };

  return (
    <section className={styles.section} aria-labelledby={titleId} aria-busy={feed.status === 'loading'}>
      <h3 id={titleId} className={styles.title}>
        Em qual tarefa trabalhar?
      </h3>
      {feed.status === 'loading' ? <SkeletonList label="Buscando as tarefas abertas…" rows={3} /> : null}
      {feed.status === 'error' ? (
        <InlineNotice tone="danger">
          <p className={styles.muted}>O Spock não conseguiu ler as tarefas abertas.</p>
          <Button variant="text" size="small" onClick={feed.reload}>
            Tentar de novo
          </Button>
        </InlineNotice>
      ) : null}
      {feed.status === 'ready' ? (
        <Tasks
          feed={feed.value}
          projectId={projectId}
          hidden={hidden}
          filter={filter}
          onFilter={setFilter}
          focus={focus}
          onFocus={setFocus}
          now={now}
          onPick={onPick}
          onRemove={remove}
          removedCount={removedCount}
          onShowRemoved={() => restoreAll(mine)}
        />
      ) : null}
    </section>
  );
}

interface TasksProps {
  feed: { items: OpenWorkItem[]; limitations: string[] };
  projectId: string;
  hidden: ReadonlySet<string>;
  filter: TaskGroupId | null;
  onFilter: (filter: TaskGroupId | null) => void;
  focus: TaskFocus | null;
  onFocus: (focus: TaskFocus | null) => void;
  now: Date;
  onPick: (item: OpenWorkItem) => void;
  onRemove: (item: OpenWorkItem) => void;
  removedCount: number;
  onShowRemoved: () => void;
}

function Tasks({
  feed,
  projectId,
  hidden,
  filter,
  onFilter,
  focus,
  onFocus,
  now,
  onPick,
  onRemove,
  removedCount,
  onShowRemoved
}: TasksProps) {
  const visible = feed.items.filter((item) => !hidden.has(hiddenTaskId(projectId, item)));
  // O resumo conta o que está na lista, para o número e as linhas baterem; sair a última tarefa de um recorte o desliga.
  const summary = summarizeTasks(visible, now);
  const activeFocus = focus && visible.some((item) => matchesFocus(item, focus, now)) ? focus : null;
  const focused = sortForDecision(visible.filter((item) => matchesFocus(item, activeFocus, now)));
  const groups = groupOpenItems(focused);
  // Se o filtro apontava para um grupo que esvaziou (a última tarefa dele saiu), a lista volta a mostrar tudo.
  const active = groups.some((group) => group.id === filter) ? filter : null;
  const shown = groups.filter((group) => active === null || group.id === active);

  return (
    <>
      {feed.limitations.length > 0 ? (
        <InlineNotice tone="warning">
          <ul className={styles.notes}>
            {feed.limitations.map((limitation) => (
              <li key={limitation}>{limitation}</li>
            ))}
          </ul>
        </InlineNotice>
      ) : null}
      {visible.length > 0 ? <TaskInsights summary={summary} focus={activeFocus} onFocus={onFocus} /> : null}
      {groups.length > 1 ? (
        <FilterChipRow aria-label="Filtrar tarefas por situação">
          <FilterChip label="Todas" selected={active === null} onClick={() => onFilter(null)} />
          {groups.map((group) => (
            <FilterChip
              key={group.id}
              label={`${group.label} (${group.items.length})`}
              selected={active === group.id}
              onClick={() => onFilter(group.id)}
            />
          ))}
        </FilterChipRow>
      ) : null}
      {shown.map((group) => (
        <div key={group.id} className={styles.group}>
          {groups.length > 1 && active === null ? <h4 className={styles.groupTitle}>{group.label}</h4> : null}
          <ul className={styles.list} role="list" aria-label={`Tarefas abertas do projeto: ${group.label}`}>
            {group.items.map((item) => (
              <TaskListItem
                key={`${item.source}:${item.key}`}
                item={item}
                now={now}
                onPick={onPick}
                onRemove={onRemove}
              />
            ))}
          </ul>
        </div>
      ))}
      {groups.length === 0 && removedCount > 0 ? (
        <p className={styles.muted}>Você removeu todas as tarefas desta lista.</p>
      ) : null}
      {removedCount > 0 ? (
        <Button variant="text" color="inherit" size="small" className={styles.showRemoved} onClick={onShowRemoved}>
          Mostrar {removedCount === 1 ? '1 tarefa removida' : `${removedCount} tarefas removidas`}
        </Button>
      ) : null}
    </>
  );
}
