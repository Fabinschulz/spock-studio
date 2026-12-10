import { readPreference, savePreference } from '@/shared/utils';
import { useCallback, useSyncExternalStore } from 'react';

/** Passando disto os ids mais antigos saem: a lista guarda o que a pessoa tirou da tela, não um histórico sem fim. */
const MAX_HIDDEN = 300;

const listeners = new Map<string, Set<() => void>>();
/** Só vale quando o armazenamento recusa a gravação: a escolha dura até fechar o aplicativo, sem a tela divergir dela. */
const unsaved = new Map<string, string>();
const parsed = new Map<string, { raw: string | null; ids: ReadonlySet<string> }>();

const EMPTY: ReadonlySet<string> = new Set();

function parseIds(raw: string | null): string[] {
  if (!raw) return [];
  try {
    const value: unknown = JSON.parse(raw);
    return Array.isArray(value) ? value.filter((id): id is string => typeof id === 'string') : [];
  } catch {
    return [];
  }
}

/** O mesmo objeto enquanto o texto guardado não muda: é o que `useSyncExternalStore` exige de um retrato estável. */
function snapshot(key: string): ReadonlySet<string> {
  const raw = readPreference(key) ?? unsaved.get(key) ?? null;
  if (raw === null) return EMPTY;
  const cached = parsed.get(key);
  if (cached && cached.raw === raw) return cached.ids;
  const ids = new Set(parseIds(raw));
  parsed.set(key, { raw, ids });
  return ids;
}

function subscribe(key: string, listener: () => void): () => void {
  const set = listeners.get(key) ?? new Set();
  set.add(listener);
  listeners.set(key, set);
  return () => void set.delete(listener);
}

/** Verdadeiro quando a escolha foi guardada de forma durável. */
function save(key: string, ids: readonly string[]): boolean {
  const raw = JSON.stringify(ids.slice(-MAX_HIDDEN));
  const persisted = savePreference(key, raw);
  if (persisted) unsaved.delete(key);
  else unsaved.set(key, raw);
  listeners.get(key)?.forEach((listener) => listener());
  return persisted;
}

export interface HiddenItems {
  /** Os ids que a pessoa tirou desta lista. */
  hidden: ReadonlySet<string>;
  /** Tira o item da lista, só da lista: o dado de origem não é tocado. Devolve falso se a escolha não pôde ser guardada. */
  hide: (id: string) => boolean;
  /** Devolve o item à lista (o "desfazer"). */
  restore: (id: string) => boolean;
  /** Devolve à lista tudo o que foi tirado dela, ou só o que `belongs` aceita (os itens de um projeto, por exemplo). */
  restoreAll: (belongs?: (id: string) => boolean) => boolean;
}

/**
 * Os itens que a pessoa dispensou de uma lista de tela, guardados no aplicativo para valerem na próxima abertura. Serve a
 * listas cujo dado vem de fora (o motor, o Jira) e não pode ser apagado daqui: o dado fica, a lista é que o esconde.
 * `storageKey` separa uma lista da outra.
 */
export function useHiddenItems(storageKey: string): HiddenItems {
  const subscribeToKey = useCallback((listener: () => void) => subscribe(storageKey, listener), [storageKey]);
  const hidden = useSyncExternalStore(subscribeToKey, () => snapshot(storageKey));

  const hide = useCallback(
    (id: string) => save(storageKey, [...[...snapshot(storageKey)].filter((kept) => kept !== id), id]),
    [storageKey]
  );
  const restore = useCallback(
    (id: string) =>
      save(
        storageKey,
        [...snapshot(storageKey)].filter((kept) => kept !== id)
      ),
    [storageKey]
  );

  const restoreAll = useCallback(
    (belongs: (id: string) => boolean = () => true) =>
      save(
        storageKey,
        [...snapshot(storageKey)].filter((kept) => !belongs(kept))
      ),
    [storageKey]
  );

  return { hidden, hide, restore, restoreAll };
}
