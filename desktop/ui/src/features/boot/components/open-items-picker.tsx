import { InlineNotice, SkeletonList, StatusChip } from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import type { OpenWorkItem } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useId } from 'react';

import type { BootApi } from '../service/boot-api';
import styles from './open-items-picker.module.scss';

const PROVIDER_LABEL: Record<string, string> = { jira: 'Jira', github: 'GitHub' };

interface OpenItemsPickerProps {
  api: BootApi;
  projectId: string;
  /** A pessoa escolheu a tarefa: quem chama abre o pedido de engenharia com ela. */
  onPick: (item: OpenWorkItem) => void;
}

/**
 * As tarefas abertas que o Spock já sincronizou. Escolher uma abre o pedido de engenharia com ela; o Spock não escolhe a
 * tarefa pela pessoa nem chama o Jira para isso.
 */
export function OpenItemsPicker({ api, projectId, onPick }: OpenItemsPickerProps) {
  const titleId = useId();
  const load = useCallback(() => api.openItems(projectId), [api, projectId]);
  const feed = useAsyncResource(load);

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
        <>
          {feed.value.limitations.length > 0 ? (
            <InlineNotice tone="warning">
              <ul className={styles.notes}>
                {feed.value.limitations.map((limitation) => (
                  <li key={limitation}>{limitation}</li>
                ))}
              </ul>
            </InlineNotice>
          ) : null}
          <ul className={styles.list} role="list" aria-label="Tarefas abertas do projeto">
            {feed.value.items.map((item) => (
              <li key={`${item.source}:${item.key}`}>
                <button
                  type="button"
                  className={styles.row}
                  aria-label={`Atuar na tarefa ${item.key}: ${item.title}`}
                  onClick={() => onPick(item)}
                >
                  <span className={styles.rowText}>
                    <span className={styles.rowTitle}>
                      {item.key} · {item.title}
                    </span>
                    <span className={styles.rowMeta}>
                      {[PROVIDER_LABEL[item.source] ?? item.source, item.type, item.priority]
                        .filter(Boolean)
                        .join(' · ')}
                    </span>
                  </span>
                  <StatusChip tone={item.statusCategory === 'inProgress' ? 'info' : 'neutral'}>
                    {item.status}
                  </StatusChip>
                </button>
              </li>
            ))}
          </ul>
        </>
      ) : null}
    </section>
  );
}
