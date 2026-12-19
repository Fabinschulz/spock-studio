import { InlineNotice, SplitView } from '@/shared/components';
import type { OpenWorkItem } from '@/shared/schema';
import type { ValueStore } from '@/shared/utils';
import { PlanPanel, type PlanFollowTarget } from '@/features/task-planning';
import { useRef, type ReactNode } from 'react';

import { groupOpenItems, taskGroupOf, taskKeyOf } from '../../domain/open-items';
import { facetsOf, isMine, matchesFilters } from '../../domain/task-filters';
import { signalsOf, type TaskSignalSources } from '../../domain/task-signals';
import { sortForDecision, summarizeTasks } from '../../domain/task-insights';
import { useTaskFilters } from '../../hooks/use-task-filters';
import { useTaskSelection } from '../../hooks/use-task-selection';
import { useTaskView, type TaskViewMemory } from '../../hooks/use-task-view';
import type { BootApi } from '../../service/boot-api';
import { TaskCard } from '../task/task-card';
import { NoMatchingTasks } from './task-empty-states';
import { TaskInsights } from '../triage/task-insights';
import { TaskPreview } from '../task/task-preview';
import { TaskSelectionBar } from '../triage/task-selection-bar';
import { TaskToolbar } from '../triage/task-toolbar';
import styles from './task-board.module.scss';

/** Largura do conteúdo (em rem) a partir da qual lista e prévia ficam lado a lado; abaixo dela a prévia vira gaveta. */
const SPLIT_AT = 52;

interface TaskBoardProps {
  api: BootApi;
  projectId: string;
  items: OpenWorkItem[];
  /** Como a pessoa conectada aparece como responsável; vazio quando a fonte não diz (então não há "só minhas"). */
  viewers: readonly string[];
  /** O que o Spock já tem de cada tarefa, para os selos. */
  signals: TaskSignalSources;
  limitations: string[];
  now: Date;
  onPick: (item: OpenWorkItem) => void;
  /** O plano aprovado pede para acompanhar o ciclo das tarefas sem sair da tela. */
  onFollowCycle?: (targets: readonly PlanFollowTarget[]) => void;
  onRemove: (item: OpenWorkItem) => void;
  /** Algo a mais na prévia da tarefa aberta (por exemplo, os anexos lidos). */
  renderPreviewExtras?: (item: OpenWorkItem) => ReactNode;
  /** Onde as tarefas marcadas ficam guardadas fora da tela, para a escolha não se perder ao navegar. */
  selectionMemory?: Pick<ValueStore<ReadonlySet<string>>, 'get' | 'set'>;
  /** Onde o plano aberto e a tarefa em prévia ficam guardados fora da tela, pelo mesmo motivo. */
  viewMemory?: Pick<ValueStore<TaskViewMemory>, 'get' | 'set'>;
  /** A pessoa pediu só as suas: o filtro já abre ligado, quando a fonte diz quem ela é. */
  initialMine?: boolean;
}

/** Resumo, busca e filtros em cima; embaixo a lista por situação e, ao lado, a prévia da tarefa escolhida. */
export function TaskBoard({
  api,
  projectId,
  items,
  viewers,
  signals,
  limitations,
  now,
  onPick,
  onFollowCycle,
  onRemove,
  renderPreviewExtras,
  selectionMemory,
  viewMemory,
  initialMine = false
}: TaskBoardProps) {
  const { filters, update, clear } = useTaskFilters(initialMine && viewers.length > 0 ? { mine: true } : undefined);
  // A tarefa aberta na prévia e as tarefas marcadas para o plano são coisas separadas: abrir o detalhe não marca nem desmarca.
  const { previewKey: selectedKey, setPreviewKey: setSelectedKey, planOpen, setPlanOpen } = useTaskView(viewMemory);
  const selection = useTaskSelection(items, selectionMemory);
  const listRef = useRef<HTMLDivElement>(null);
  // Um plano guardado cuja seleção sumiu (tarefas removidas ou concluídas enquanto a pessoa estava fora) não pode reabrir sozinho depois.
  if (planOpen && selection.items.length === 0) setPlanOpen(false);

  // A situação não entra nos números dos chips: cada um mostra quanto sobraria ao escolhê-lo.
  const pool = items.filter((item) => matchesFilters(item, { ...filters, status: null }, now, viewers));
  const matching = sortForDecision(items.filter((item) => matchesFilters(item, filters, now, viewers)));
  const groups = groupOpenItems(matching);
  const statuses = groupOpenItems(items).map(({ id }) => ({
    id,
    count: pool.filter((item) => taskGroupOf(item) === id).length
  }));
  const summary = summarizeTasks(items, now);
  const mineCount = viewers.length > 0 ? pool.filter((item) => isMine(item, viewers)).length : null;
  const shownChecked = matching.filter((item) => selection.has(item)).length;
  const selected = items.find((item) => taskKeyOf(item) === selectedKey) ?? null;

  // O plano some junto com a última marca: marcar outras tarefas depois não pode abrir um plano que ninguém pediu.
  const toggle = (item: OpenWorkItem) => {
    if (selection.has(item) && selection.items.length === 1) setPlanOpen(false);
    selection.toggle(item);
  };

  // Escolher a tarefa leva o pedido dela para onde a pessoa estiver; a prévia, que já cumpriu o papel, não fica por cima.
  const pick = (item: OpenWorkItem) => {
    setSelectedKey(null);
    onPick(item);
  };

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
        mineCount={mineCount}
        onFilter={update}
        onClear={clear}
      />
      <TaskSelectionBar
        shown={matching.length}
        shownChecked={shownChecked}
        checked={selection.items.length}
        planOpen={planOpen && selection.items.length >= 2}
        onToggleAll={() => {
          if (shownChecked < matching.length) return selection.addAll(matching);
          selection.removeAll(matching);
          if (selection.items.every((item) => matching.includes(item))) setPlanOpen(false);
        }}
        onClear={() => {
          selection.clear();
          setPlanOpen(false);
        }}
        onPlan={() => setPlanOpen(true)}
        onOpenOne={() => selection.items[0] && pick(selection.items[0])}
      />
      {planOpen && selection.items.length >= 1 ? (
        <PlanPanel
          api={api.planning}
          projectId={projectId}
          selected={selection.items}
          onDeselect={selection.remove}
          onClose={() => setPlanOpen(false)}
          onOpenFirstWork={pick}
          onFollowCycle={onFollowCycle}
        />
      ) : null}
      <SplitView
        title="Prévia da tarefa"
        splitAt={SPLIT_AT}
        onClose={closePreview}
        detail={
          selected ? (
            <TaskPreview
              item={selected}
              now={now}
              signals={signalsOf(selected, signals)}
              onPick={() => pick(selected)}
              extras={renderPreviewExtras?.(selected)}
            />
          ) : null
        }
      >
        <div ref={listRef} className={styles.list}>
          {selected ? null : (
            <p className={styles.hint}>Marque as tarefas para planejar, ou abra uma para ver o detalhe.</p>
          )}
          {groups.length === 0 ? <NoMatchingTasks total={items.length} onClear={clear} /> : null}
          {groups.map((group) => (
            <div key={group.id} className={styles.group}>
              <h4 className={styles.groupTitle}>
                {group.label} <span className={styles.count}>{group.items.length}</span>
              </h4>
              <ul className={styles.items} aria-label={`Tarefas abertas do projeto: ${group.label}`}>
                {group.items.map((item) => (
                  <TaskCard
                    key={taskKeyOf(item)}
                    item={item}
                    now={now}
                    selected={taskKeyOf(item) === selectedKey}
                    onSelect={(picked) => setSelectedKey(taskKeyOf(picked))}
                    checked={selection.has(item)}
                    onToggle={toggle}
                    signals={signalsOf(item, signals)}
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
