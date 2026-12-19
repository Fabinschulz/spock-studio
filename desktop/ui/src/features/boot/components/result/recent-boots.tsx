import {
  AppIcon,
  InlineNotice,
  RecentListItem,
  RemoveFromListAction,
  SkeletonList,
  StatusChip
} from '@/shared/components';
import { useAsyncResource, useHiddenItems, type UndoNotice } from '@/shared/hooks';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useEffect, useId, useRef } from 'react';

import { canResume, listedLabel, listedTone, type BootListItem } from '../../domain/boot-labels';
import type { BootApi } from '../../service/boot-api';
import styles from './recent-boots.module.scss';

const MAX_ROWS = 5;
const HIDDEN_KEY = 'spock.home.hidden.boots';

interface RecentBootsProps {
  api: BootApi;
  projectId: string;
  /** Há um Boot em preparo: o motor atende um por vez, então retomar e abrir esperam. */
  busy: boolean;
  /** Muda quando a Home mostra um Boot novo: a lista relê para trazer o que acabou de acontecer. */
  refreshKey: string | null;
  onResume: (bootId: string) => Promise<unknown>;
  onOpen: (bootId: string) => Promise<unknown>;
  /** Avisa a Home de que a pessoa tirou uma linha, com o caminho de volta. */
  onRemoved: (notice: UndoNotice) => void;
}

const time = (item: BootListItem) => Date.parse(item.createdAt) || 0;

/** Os mais novos primeiro; o que a queda deixou no meio fica à vista mesmo antigo, porque é o que dá para retomar. */
function visible(boots: readonly BootListItem[]): BootListItem[] {
  return [...boots].sort((a, b) => time(b) - time(a)).filter((item, index) => index < MAX_ROWS || canResume(item));
}

/**
 * Os últimos pedidos preparados neste projeto. Um que a queda do aplicativo deixou no meio tem o botão Retomar; os que
 * têm resultado abrem no mesmo cartão da Home. Sem nenhum Boot o bloco não aparece.
 *
 * A lixeira só esconde a linha desta lista; o pedido continua registrado no motor. O que ainda dá para retomar não tem
 * lixeira, para não sumir da vista um trabalho interrompido.
 */
export function RecentBoots({ api, projectId, busy, refreshKey, onResume, onOpen, onRemoved }: RecentBootsProps) {
  const titleId = useId();
  const load = useCallback(() => api.list(projectId), [api, projectId]);
  const feed = useAsyncResource(load, { keepPrevious: true });
  const { reload } = feed;
  const { hidden, hide, restore, restoreAll } = useHiddenItems(HIDDEN_KEY);

  const seenKey = useRef(refreshKey);
  useEffect(() => {
    if (seenKey.current === refreshKey) return;
    seenKey.current = refreshKey;
    if (refreshKey) reload();
  }, [refreshKey, reload]);

  const resume = async (bootId: string) => {
    // Uma retomada que deu certo já muda `refreshKey`; só a que falhou precisa reler, porque a lista pode estar velha.
    if ((await onResume(bootId)) === null) reload();
  };

  const remove = (item: BootListItem) => {
    const saved = hide(item.id);
    onRemoved({
      message: saved
        ? 'Pedido removido da lista. Ele continua registrado no Spock.'
        : 'Pedido removido da lista até fechar o aplicativo: não foi possível guardar a escolha.',
      undo: () => restore(item.id)
    });
  };

  const listed = feed.status === 'ready' ? feed.value.boots : [];
  const boots = listed.filter((item) => !hidden.has(item.id));
  // Só os removidos que esta lista ainda traz: o que o motor já não devolve não há o que mostrar de volta.
  const removed = new Set(listed.filter((item) => hidden.has(item.id)).map((item) => item.id));
  if (feed.status === 'ready' && listed.length === 0) return null;

  return (
    <section className={styles.section} aria-labelledby={titleId} aria-busy={feed.status === 'loading'}>
      <h2 id={titleId} className={styles.title}>
        Pedidos recentes
      </h2>
      {feed.status === 'loading' ? <SkeletonList label="Buscando os últimos pedidos…" rows={3} /> : null}
      {feed.status === 'error' ? (
        <InlineNotice tone="danger">
          <p className={styles.muted}>O Spock não conseguiu buscar os últimos pedidos.</p>
          <Button variant="text" size="small" onClick={reload}>
            Tentar de novo
          </Button>
        </InlineNotice>
      ) : null}
      {feed.status === 'ready' ? (
        <ul className={styles.list} role="list" aria-label="Últimos pedidos do projeto">
          {visible(boots).map((item) => {
            const title = item.headline ?? item.objective ?? 'Pedido sem resumo';
            const meta = [
              formatEngineDate(item.createdAt),
              item.recoveredByBootId ? 'recuperado' : null,
              item.recoversBootId ? 'recupera outro' : null
            ]
              .filter(Boolean)
              .join(' · ');
            const resumable = canResume(item);
            return (
              <RecentListItem
                key={item.id}
                icon={<AppIcon name="task" size="inherit" />}
                title={title}
                meta={meta}
                status={<StatusChip tone={listedTone(item)}>{listedLabel(item)}</StatusChip>}
                disabled={busy}
                openLabel={`Abrir: ${title} ${meta} ${listedLabel(item)}`}
                onOpen={item.headline === null ? undefined : () => void onOpen(item.id)}
                actions={
                  <>
                    {resumable ? (
                      <Button
                        variant="outlined"
                        size="small"
                        disabled={busy}
                        aria-label={`Retomar: ${title.replace(/\.$/, '')}`}
                        onClick={() => void resume(item.id)}
                      >
                        Retomar
                      </Button>
                    ) : (
                      <RemoveFromListAction itemLabel={title} onRemove={() => remove(item)} />
                    )}
                  </>
                }
              />
            );
          })}
        </ul>
      ) : null}
      {removed.size > 0 ? (
        <Button
          variant="text"
          color="inherit"
          size="small"
          className={styles.showRemoved}
          onClick={() => restoreAll((id) => removed.has(id))}
        >
          Mostrar {removed.size === 1 ? '1 pedido removido' : `${removed.size} pedidos removidos`}
        </Button>
      ) : null}
    </section>
  );
}
