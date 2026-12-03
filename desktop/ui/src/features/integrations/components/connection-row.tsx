import { formatEngineDate } from '@/shared/utils';
import { ConfirmAction, Disclosure, StatusChip, SuccessState, SurfaceCard } from '@/shared/components';
import type { Connection, ConnectionReach, Connector } from '@/shared/schema';
import { Button, TextField } from '@mariliz/ui-kit';
import { useState, type FormEvent } from 'react';

import { CONNECTION_STATUS } from '../domain/labels';
import { ConnectionReachSummary } from './connection-reach';
import styles from './connection-row.module.scss';

interface ConnectionRowProps {
  connection: Connection;
  connector: Connector | undefined;
  /** Nulo quando o motor não conseguiu dizer. */
  reach: ConnectionReach | null;
  busy: boolean;
  /** A ação desta conexão que está rodando, para o botão dela dizer o que faz. */
  running?: string | null;
  notice?: string | null;
  onTest: () => void;
  /** Devolve verdadeiro quando o provedor aceitou a nova credencial. */
  onRotate: (secret: string) => Promise<boolean>;
  onDisconnect: () => void;
  onRemove: () => void;
}

type Mode = 'idle' | 'confirming-disconnect' | 'confirming-remove';

export function ConnectionRow({
  connection,
  connector,
  reach,
  busy,
  running = null,
  notice,
  onTest,
  onRotate,
  onDisconnect,
  onRemove
}: ConnectionRowProps) {
  const [mode, setMode] = useState<Mode>('idle');
  const [secret, setSecret] = useState('');
  const status = CONNECTION_STATUS[connection.status];
  const connected = connection.status !== 'disconnected';
  const providerLabel = connector?.name ?? connection.provider;

  const rotate = async (event: FormEvent) => {
    event.preventDefault();
    if (secret.trim().length < 8) return;
    if (await onRotate(secret.trim())) setSecret('');
  };

  return (
    <li>
      <SurfaceCard className={styles.connection}>
        <div className={styles.header}>
          <div className={styles.titles}>
            <h3 className={styles.name}>{connection.name}</h3>
            <p className={styles.blurb}>
              {providerLabel} · {connection.account}
            </p>
          </div>
          <div className={styles.badges}>
            <StatusChip tone={status.tone}>{status.label}</StatusChip>
          </div>
        </div>

        <div className={styles.details}>
          <p className={styles.hint}>
            {connection.scopes.length > 0
              ? `Escopos: ${connection.scopes.join(', ')}`
              : (connector?.scopesNote ?? 'O provedor não informa escopos.')}
            {` · conferida ${formatEngineDate(connection.checkedAt)}`}
            {connection.projects === 0
              ? ' · nenhum projeto vinculado'
              : ` · ${connection.projects} ${connection.projects === 1 ? 'vínculo' : 'vínculos'}`}
          </p>
          <ConnectionReachSummary connection={connection} connector={connector} reach={reach} />
          {connection.lastError ? (
            <p className={styles.error}>
              {connection.lastError.message} ({formatEngineDate(connection.lastError.at)})
            </p>
          ) : null}
        </div>

        <Disclosure summary={`Atualizar credencial de ${connection.name}`}>
          <form className={styles.form} aria-label={`Nova credencial de ${connection.name}`} onSubmit={rotate}>
            <TextField
              label={connector?.secret.label ?? 'Credencial'}
              type="password"
              autoComplete="off"
              fullWidth
              value={secret}
              disabled={busy}
              onChange={(event) => setSecret(event.target.value)}
              helperText="Pelo menos 8 caracteres. A nova credencial é conferida com o provedor antes de substituir a atual."
              slotProps={{ htmlInput: { spellCheck: false } }}
            />
            <div className={styles.actions}>
              <Button type="submit" variant="contained" disabled={busy || secret.trim().length < 8}>
                {running === 'rotate' ? 'Salvando…' : 'Salvar credencial'}
              </Button>
            </div>
          </form>
        </Disclosure>

        {mode === 'confirming-disconnect' ? (
          <ConfirmAction
            label={`Desconectar ${connection.name}`}
            confirmLabel="Apagar credencial"
            busy={busy}
            onConfirm={() => {
              setMode('idle');
              onDisconnect();
            }}
            onCancel={() => setMode('idle')}
          >
            A credencial será apagada deste computador. O que já foi sincronizado continua disponível, sem novas
            leituras.
          </ConfirmAction>
        ) : null}

        {mode === 'confirming-remove' ? (
          <ConfirmAction
            label={`Remover ${connection.name}`}
            confirmLabel="Remover conexão"
            busy={busy}
            onConfirm={() => {
              setMode('idle');
              onRemove();
            }}
            onCancel={() => setMode('idle')}
          >
            A conexão sai da lista e a credencial é apagada deste computador. Para usá-la de novo, será preciso conectar
            outra vez, com uma credencial nova.
          </ConfirmAction>
        ) : null}

        {mode === 'idle' ? (
          <div className={styles.actions}>
            {connected ? (
              <Button type="button" variant="outlined" disabled={busy} onClick={onTest}>
                {running === 'test' ? 'Testando…' : 'Testar'}
              </Button>
            ) : null}
            {connected ? (
              <Button type="button" variant="outlined" disabled={busy} onClick={() => setMode('confirming-disconnect')}>
                {running === 'disconnect' ? 'Desconectando…' : 'Desconectar'}
              </Button>
            ) : null}
            {connection.projects === 0 ? (
              <Button type="button" variant="outlined" disabled={busy} onClick={() => setMode('confirming-remove')}>
                Remover
              </Button>
            ) : null}
          </div>
        ) : null}

        {notice ? <SuccessState>{notice}</SuccessState> : null}
      </SurfaceCard>
    </li>
  );
}
