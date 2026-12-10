import { ActivityList, RunDetailPanel, type ActivityFeed } from '@/features/runs';
import type { EngineClient } from '@/shared/api';
import { useHiddenItems, type UndoNotice } from '@/shared/hooks';
import { pathTo } from '@/shared/routing';
import type { RunItem } from '@/shared/schema';
import { useId, useState } from 'react';
import { Link } from 'react-router';

import styles from './recent-activity.module.scss';

const MAX_ROWS = 3;
const HIDDEN_KEY = 'spock.home.hidden.runs';

interface RecentActivityProps {
  client: EngineClient;
  /** O que o motor listou; quem lê e relê o motor é a Home, porque o resumo do topo usa os mesmos números. */
  feed: ActivityFeed;
  /** Avisa a Home de que a pessoa tirou uma linha, com o caminho de volta. */
  onRemoved: (notice: UndoNotice) => void;
}

/**
 * Um resumo discreto para continuar o trabalho: primeiro o que espera a pessoa, depois o que terminou por último. Sem
 * nada para mostrar o bloco não aparece: a lista completa fica em Atividade.
 *
 * A lixeira vale só para as execuções que já terminaram e só esconde a linha daqui: a execução continua no diário e em
 * Atividade. O que espera a pessoa ou está andando não tem lixeira, para um pedido de aprovação não sumir da vista.
 */
export function RecentActivity({ client, feed, onRemoved }: RecentActivityProps) {
  const titleId = useId();
  const { hidden, hide, restore } = useHiddenItems(HIDDEN_KEY);
  const [opened, setOpened] = useState<RunItem | null>(null);

  const { tasks } = feed;
  const recent = feed.recent.filter((run) => !hidden.has(run.runId));
  if (tasks.length === 0 && recent.length === 0) return null;

  const remove = (run: RunItem) => {
    const saved = hide(run.runId);
    onRemoved({
      message: saved
        ? 'Atividade removida da lista. A execução continua registrada em Atividade.'
        : 'Atividade removida da lista até fechar o aplicativo: não foi possível guardar a escolha.',
      undo: () => restore(run.runId)
    });
  };

  return (
    <section className={styles.section} aria-labelledby={titleId}>
      <div className={styles.header}>
        <h2 id={titleId} className={styles.title}>
          Atividade recente
        </h2>
        <Link to={pathTo('runs')} className={styles.all}>
          Ver toda a atividade
        </Link>
      </div>
      {tasks.length > 0 ? (
        <ActivityList label="Esperando você ou em andamento" runs={tasks.slice(0, MAX_ROWS)} onOpen={setOpened} />
      ) : null}
      {recent.length > 0 ? (
        <ActivityList label="Últimas execuções" runs={recent.slice(0, MAX_ROWS)} onOpen={setOpened} onRemove={remove} />
      ) : null}
      <RunDetailPanel client={client} run={opened} onClose={() => setOpened(null)} />
    </section>
  );
}
