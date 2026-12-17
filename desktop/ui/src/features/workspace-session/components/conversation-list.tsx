import { errorMessage } from '@/shared/api';
import {
  ActionMenu,
  type ActionMenuItem,
  AppIcon,
  ConfirmAction,
  InlineNotice,
  InputField,
  SearchField
} from '@/shared/components';
import type { WorkspaceSessionSummary } from '@/shared/schema';
import { cn, formatRecentDateTime } from '@/shared/utils';
import { Button, Checkbox } from '@mariliz/ui-kit';
import { useDeferredValue, useEffect, useRef, useState, type FormEvent } from 'react';

import { useSessionList } from '../hooks/use-session-list';
import type { WorkspaceSessionApi } from '../service/workspace-session-api';
import styles from './conversation-list.module.scss';

interface ConversationListProps {
  api: WorkspaceSessionApi;
  projectId: string;
  /** A conversa aberta na Home; marcada na lista. */
  currentSessionId: string;
  /** Muda quando a conversa aberta recebe mensagem: a lista relê a ordem e os títulos. */
  refreshKey?: string | number | null;
  onSelect: (sessionId: string) => void;
  /** A conversa aberta deixou de existir (excluída): a Home volta para outra. */
  onRemoved: (sessionId: string) => void;
}

type Pending =
  { kind: 'rename'; session: WorkspaceSessionSummary } | { kind: 'delete'; session: WorkspaceSessionSummary };

/** Conversas do projeto: retomar, buscar, renomear, arquivar e excluir (com confirmação). */
export function ConversationList({
  api,
  projectId,
  currentSessionId,
  refreshKey = null,
  onSelect,
  onRemoved
}: ConversationListProps) {
  const [query, setQuery] = useState('');
  const deferredQuery = useDeferredValue(query);
  const [includeArchived, setIncludeArchived] = useState(false);
  const [pending, setPending] = useState<Pending | null>(null);
  const [title, setTitle] = useState('');
  const [busy, setBusy] = useState(false);
  const [failure, setFailure] = useState<string | null>(null);
  const renameField = useRef<HTMLInputElement | null>(null);
  const renaming = pending?.kind === 'rename' ? pending.session.sessionId : null;
  // A pessoa pediu para renomear: o foco vai para o nome, pronto para digitar.
  useEffect(() => {
    if (renaming) renameField.current?.focus();
  }, [renaming]);
  const list = useSessionList(api, projectId, true, { query: deferredQuery, includeArchived, refreshKey });

  const run = async (action: () => Promise<unknown>, fallback: string) => {
    setBusy(true);
    setFailure(null);
    try {
      await action();
      setPending(null);
      await list.reload();
    } catch (cause) {
      setFailure(errorMessage(cause, fallback));
    } finally {
      setBusy(false);
    }
  };

  const rename = (event: FormEvent) => {
    event.preventDefault();
    if (pending?.kind !== 'rename' || !title.trim()) return;
    const { sessionId } = pending.session;
    void run(() => api.rename(projectId, sessionId, title.trim()), 'Não foi possível renomear a conversa.');
  };

  const remove = (session: WorkspaceSessionSummary) =>
    void run(async () => {
      await api.remove(projectId, session.sessionId);
      onRemoved(session.sessionId);
    }, 'Não foi possível excluir a conversa.');

  const actionsOf = (session: WorkspaceSessionSummary): ActionMenuItem[] => [
    {
      id: 'rename',
      label: 'Renomear',
      icon: 'rename',
      onSelect: () => {
        setTitle(session.named ? session.title : '');
        setPending({ kind: 'rename', session });
      }
    },
    session.archivedAt
      ? {
          id: 'unarchive',
          label: 'Desarquivar',
          icon: 'unarchive',
          onSelect: () =>
            void run(() => api.archive(projectId, session.sessionId, false), 'Não foi possível desarquivar a conversa.')
        }
      : {
          id: 'archive',
          label: 'Arquivar',
          icon: 'archive',
          onSelect: () =>
            void run(() => api.archive(projectId, session.sessionId, true), 'Não foi possível arquivar a conversa.')
        },
    {
      id: 'delete',
      label: 'Excluir',
      icon: 'remove',
      tone: 'danger',
      onSelect: () => setPending({ kind: 'delete', session })
    }
  ];

  const sessions = list.state.status === 'ready' ? list.state.sessions : [];

  return (
    <section className={styles.list} aria-label="Conversas do projeto">
      <div className={styles.filters}>
        <SearchField
          density="compact"
          label="Buscar nas conversas"
          placeholder="Buscar nas conversas"
          value={query}
          onChange={(event) => setQuery(event.target.value)}
        />
        <Checkbox
          label="Mostrar arquivadas"
          checked={includeArchived}
          onChange={(event) => setIncludeArchived(event.target.checked)}
        />
      </div>

      {failure ? <InlineNotice tone="danger">{failure}</InlineNotice> : null}
      {list.state.status === 'failed' ? <InlineNotice tone="danger">{list.state.message}</InlineNotice> : null}

      {list.state.status === 'ready' && sessions.length === 0 ? (
        <p className={styles.empty}>
          {deferredQuery.trim() ? 'Nenhuma conversa com esse texto.' : 'Ainda não há conversas neste projeto.'}
        </p>
      ) : null}

      <ul className={styles.items} aria-busy={list.state.status === 'loading' || undefined}>
        {sessions.map((session) => {
          const current = session.sessionId === currentSessionId;
          const editing = pending?.session.sessionId === session.sessionId ? pending : null;
          return (
            <li key={session.sessionId} className={cn(styles.item, current && styles.current)}>
              {editing?.kind === 'rename' ? (
                <form className={styles.rename} onSubmit={rename} aria-label={`Renomear ${session.title}`}>
                  <InputField
                    label="Nome da conversa"
                    size="small"
                    value={title}
                    inputRef={renameField}
                    slotProps={{ htmlInput: { maxLength: 80 } }}
                    onChange={(event) => setTitle(event.target.value)}
                    onKeyDown={(event) => {
                      if (event.key === 'Escape') setPending(null);
                    }}
                  />
                  <div className={styles.renameActions}>
                    <Button type="button" variant="text" size="small" onClick={() => setPending(null)}>
                      Cancelar
                    </Button>
                    <Button type="submit" variant="contained" size="small" disabled={busy || !title.trim()}>
                      Salvar
                    </Button>
                  </div>
                </form>
              ) : editing?.kind === 'delete' ? (
                <ConfirmAction
                  label={`Excluir ${session.title}`}
                  confirmLabel="Excluir"
                  busy={busy}
                  onConfirm={() => remove(session)}
                  onCancel={() => setPending(null)}
                >
                  Excluir “{session.title}”? As mensagens dela somem e não dá para desfazer.
                </ConfirmAction>
              ) : (
                <>
                  <Button
                    variant="text"
                    color="inherit"
                    className={styles.open}
                    aria-current={current ? 'true' : undefined}
                    onClick={() => onSelect(session.sessionId)}
                  >
                    <span className={styles.title}>
                      <AppIcon name={session.archivedAt ? 'archive' : 'conversation'} size="sm" />
                      <span className={styles.titleText}>{session.title}</span>
                    </span>
                    <span className={styles.meta}>
                      {formatRecentDateTime(Date.parse(session.updatedAt))}
                      {session.archivedAt ? ' · arquivada' : null}
                    </span>
                  </Button>
                  <ActionMenu label={`Ações de ${session.title}`} items={actionsOf(session)} disabled={busy} />
                </>
              )}
            </li>
          );
        })}
      </ul>
    </section>
  );
}
