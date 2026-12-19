import type { PlanFollowTarget } from '@/features/task-planning';
import { InlineNotice, SkeletonList } from '@/shared/components';
import { useAsyncResource, useHiddenItems, type UndoNotice } from '@/shared/hooks';
import type { OpenWorkItem } from '@/shared/schema';
import type { ValueStore } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useId, useRef, useState, type ReactNode } from 'react';

import { providerLabel } from '../../domain/boot-labels';
import { hiddenTaskId } from '../../domain/open-items';
import { useTaskRefresh } from '../../hooks/use-task-refresh';
import { useTaskSignals } from '../../hooks/use-task-signals';
import type { TaskViewMemory } from '../../hooks/use-task-view';
import type { BootApi } from '../../service/boot-api';
import styles from './open-items-picker.module.scss';
import { NoOpenTasks, ReadingTasks } from './task-empty-states';
import { TaskBoard } from './task-board';
import { TaskPickerHeader } from './task-picker-header';

const HIDDEN_KEY = 'spock.home.hidden.tasks';
/** O mais que o motor entrega por leitura. */
const MAX_REQUESTED = 100;

interface OpenItemsPickerProps {
  api: BootApi;
  projectId: string;
  /** A pessoa escolheu a tarefa: quem chama abre o pedido de engenharia com ela. */
  onPick: (item: OpenWorkItem) => void;
  /** O plano aprovado pede para acompanhar o ciclo das tarefas sem sair da tela. */
  onFollowCycle?: (targets: readonly PlanFollowTarget[]) => void;
  /** Avisa a Home de que a pessoa tirou uma tarefa da lista, com o caminho de volta. */
  onRemoved: (notice: UndoNotice) => void;
  /** Algo a mais na prévia da tarefa aberta, de outra frente (os anexos lidos): o seletor não sabe o que é. */
  renderPreviewExtras?: (item: OpenWorkItem) => ReactNode;
  /** Guarda as tarefas marcadas fora da tela: sair da Home e voltar não desmarca nada. */
  selectionMemory?: Pick<ValueStore<ReadonlySet<string>>, 'get' | 'set'>;
  /** Guarda o plano aberto e a tarefa em prévia fora da tela, no mesmo espírito. */
  viewMemory?: Pick<ValueStore<TaskViewMemory>, 'get' | 'set'>;
  /** A pessoa pediu só as suas ("minhas tarefas"): o quadro abre com esse filtro. */
  initialMine?: boolean;
}

/**
 * As tarefas abertas que o Spock já sincronizou, agrupadas pelo estado. Abrir uma mostra a prévia dela; marcar uma abre o pedido de
 * engenharia com ela e marcar várias as planeja em conjunto. O Spock não escolhe a tarefa pela pessoa. A lista em si só lê o que está guardado; manter o guardado
 * perto do Jira é da sincronização que a abertura da lista pede quando a última leitura está velha (e do botão Atualizar).
 *
 * A lixeira só esconde a tarefa desta lista, por projeto: o item no Jira ou no GitHub e os dados recebidos não mudam.
 */
export function OpenItemsPicker({
  api,
  projectId,
  onPick,
  onFollowCycle,
  onRemoved,
  renderPreviewExtras,
  selectionMemory,
  viewMemory,
  initialMine
}: OpenItemsPickerProps) {
  const titleId = useId();
  // O teto pedido vai por ref para `load` continuar o mesmo: trocá-lo voltaria ao esqueleto e desmontaria a lista com a seleção dentro.
  const requested = useRef<number | undefined>(undefined);
  const load = useCallback(() => api.openItems(projectId, requested.current), [api, projectId]);
  // Recarregar depois de sincronizar não pode piscar o esqueleto: a lista antiga fica até a nova chegar.
  const feed = useAsyncResource(load, { keepPrevious: true });
  const refresh = useTaskRefresh(api, projectId, feed.reload);
  const signals = useTaskSignals(api, projectId, feed.status === 'ready' ? feed.value : null);
  const loadMore = () => {
    requested.current = MAX_REQUESTED;
    feed.reload();
  };
  const { hidden, hide, restore, restoreAll } = useHiddenItems(HIDDEN_KEY);
  // Um só instante por abertura da lista: a idade das tarefas não muda de uma linha para outra.
  const [now] = useState(() => new Date());

  const ready = feed.status === 'ready' ? feed.value : null;
  // Até a fonte ser conferida, sincronizada e a lista relida, vazio não quer dizer "sem tarefa".
  const reading = refresh.phase === 'checking' || refresh.phase === 'syncing' || feed.refreshing;
  const visible = ready?.items.filter((item) => !hidden.has(hiddenTaskId(projectId, item))) ?? [];
  const mine = (id: string) => id.startsWith(`${projectId}:`);
  const removedCount = [...hidden].filter(mine).length;

  const remove = (item: OpenWorkItem) => {
    const id = hiddenTaskId(projectId, item);
    const saved = hide(id);
    const origin = providerLabel(item.source);
    onRemoved({
      message: saved
        ? `Tarefa ${item.key} removida da lista. Ela continua no ${origin}.`
        : `Tarefa ${item.key} removida da lista até fechar o aplicativo: não foi possível guardar a escolha.`,
      undo: () => restore(id)
    });
  };

  return (
    <section className={styles.section} aria-labelledby={titleId} aria-busy={feed.status === 'loading'}>
      <TaskPickerHeader
        titleId={titleId}
        feed={ready}
        shown={visible.length}
        refresh={refresh}
        onLoadMore={ready && ready.items.length < MAX_REQUESTED ? loadMore : undefined}
      />
      {feed.status === 'loading' ? <SkeletonList label="Buscando as tarefas abertas…" rows={3} /> : null}
      {feed.status === 'error' ? (
        <InlineNotice tone="danger">
          <p className={styles.muted}>
            O Spock não conseguiu ler as tarefas abertas. Confira se as fontes do projeto (Jira ou GitHub) continuam
            conectadas e tente de novo.
          </p>
          <Button variant="text" size="small" onClick={feed.reload}>
            Tentar de novo
          </Button>
        </InlineNotice>
      ) : null}
      {ready && visible.length > 0 ? (
        <TaskBoard
          api={api}
          projectId={projectId}
          items={visible}
          viewers={ready.viewers ?? []}
          signals={signals}
          limitations={ready.limitations}
          now={now}
          onPick={onPick}
          onFollowCycle={onFollowCycle}
          onRemove={remove}
          renderPreviewExtras={renderPreviewExtras}
          selectionMemory={selectionMemory}
          initialMine={initialMine}
          viewMemory={viewMemory}
        />
      ) : null}
      {ready && visible.length === 0 ? (
        reading && removedCount === 0 ? (
          <ReadingTasks source={refresh.sourceLabel} />
        ) : (
          <NoOpenTasks removed={removedCount > 0} />
        )
      ) : null}
      {removedCount > 0 ? (
        <Button
          variant="text"
          color="inherit"
          size="small"
          className={styles.showRemoved}
          onClick={() => restoreAll(mine)}
        >
          Mostrar {removedCount === 1 ? '1 tarefa removida' : `${removedCount} tarefas removidas`}
        </Button>
      ) : null}
    </section>
  );
}
