import { formatEngineDate, healthTone } from '@/shared/utils';
import { ConfirmGate, Disclosure, StatusChip, SurfaceCard } from '@/shared/components';
import type { CloudConnection, CloudProvider, CloudRead } from '@/shared/schema';
import { Button, Drawer } from '@mariliz/ui-kit';
import { useState } from 'react';

import styles from '../cloud-page.module.scss';
import { PERMISSION_STATE, capabilityTitle, identityText, permissionSummary } from '../domain/labels';
import type { CloudLoginState } from '../hooks/use-cloud-login';
import { CloudLoginPanel } from './cloud-login-panel';
import { CloudReadTable } from './cloud-read-table';
import rowStyles from './cloud-connection-row.module.scss';

interface CloudConnectionRowProps {
  connection: CloudConnection;
  provider: CloudProvider | undefined;
  busy: boolean;
  /** A ação desta conexão que está rodando, para o botão dela dizer o que faz. */
  running?: string | null;
  /** O login desta tela: só mostra o painel quando é desta conexão que ele trata. */
  login: CloudLoginState;
  onLogin: () => void;
  onCancelLogin: () => void;
  onValidate: () => void;
  onPermissions: () => void;
  onRemove: () => void;
  onRead: (capability: string) => Promise<CloudRead | null>;
}

export function CloudConnectionRow({
  connection,
  provider,
  busy,
  running = null,
  login,
  onLogin,
  onCancelLogin,
  onValidate,
  onPermissions,
  onRemove,
  onRead
}: CloudConnectionRowProps) {
  const [read, setRead] = useState<CloudRead | null>(null);
  const { health } = connection;
  const mechanism = provider?.mechanisms.find((option) => option.id === connection.settings.mechanism);
  const allowed = connection.permissions.filter((permission) => permission.state === 'allowed');
  const providerLabel = provider?.name ?? connection.provider;
  const readTitle = read ? capabilityTitle(provider, read.capability) : undefined;
  // Sem credencial ou vencida: o Spock roda o login do CLI do provedor por você. Fora disso o botão não ajuda.
  const needsLogin = connection.status === 'notAuthenticated' || connection.status === 'expired';
  const mine = login.connectionId === connection.id;
  const loggingIn = mine && login.phase !== 'idle';
  const loginError = mine && login.phase === 'idle' ? login.error : null;

  return (
    <li>
      <SurfaceCard className={rowStyles.connection}>
        <div className={rowStyles.header}>
          <div className={rowStyles.titles}>
            <h3 className={rowStyles.name}>{connection.name}</h3>
            <p className={rowStyles.blurb}>
              {providerLabel} · {mechanism?.label ?? connection.settings.mechanism}
            </p>
          </div>
          <div className={rowStyles.badges}>
            <StatusChip tone={healthTone(health)}>{health.label}</StatusChip>
          </div>
        </div>

        <div className={rowStyles.details}>
          <p className={rowStyles.hint}>{identityText(connection)}</p>
          <p className={rowStyles.hint}>
            {connection.settings.values.region ? `Região: ${connection.settings.values.region} · ` : ''}
            {permissionSummary(connection)}
            {` · conferida ${formatEngineDate(connection.checkedAt)}`}
            {connection.projects === 0
              ? ' · nenhum projeto vinculado'
              : ` · ${connection.projects} ${connection.projects === 1 ? 'projeto' : 'projetos'}`}
          </p>
          {health.message ? (
            <p className={rowStyles.error}>
              {health.message} {health.fix}
            </p>
          ) : null}
          {loginError ? (
            <p className={rowStyles.error} role="alert">
              {loginError}
            </p>
          ) : null}
        </div>

        {loggingIn ? <CloudLoginPanel login={login} onCancel={onCancelLogin} /> : null}

        <Disclosure summary={`Permissões de ${connection.name}`}>
          <ul className={rowStyles.permissions} aria-label={`Permissões de ${connection.name}`}>
            {connection.permissions.map((permission) => (
              <li key={permission.capability} style={{ display: 'contents' }}>
                <span>{capabilityTitle(provider, permission.capability)}</span>
                <StatusChip tone={PERMISSION_STATE[permission.state].tone}>
                  {PERMISSION_STATE[permission.state].label}
                </StatusChip>
              </li>
            ))}
          </ul>
        </Disclosure>

        {allowed.length > 0 ? (
          <div className={rowStyles.actions} aria-label={`Explorar ${connection.name}`}>
            {allowed.map((permission) => (
              <Button
                key={permission.capability}
                type="button"
                variant="outlined"
                size="small"
                disabled={busy}
                onClick={async () => setRead(await onRead(permission.capability))}
              >
                Ver {capabilityTitle(provider, permission.capability)}
              </Button>
            ))}
          </div>
        ) : null}

        <ConfirmGate
          label={`Remover ${connection.name}`}
          confirmLabel="Remover conexão"
          busy={busy}
          message="Só o registro sai do Spock Studio. A credencial nunca esteve com ele e continua onde estava."
          onConfirm={onRemove}
        >
          {(ask) => (
            <div className={rowStyles.actions}>
              {needsLogin ? (
                <Button type="button" variant="contained" disabled={busy || login.phase !== 'idle'} onClick={onLogin}>
                  {loggingIn ? 'Entrando…' : 'Entrar na conta'}
                </Button>
              ) : null}
              <Button type="button" variant="outlined" disabled={busy} onClick={onValidate}>
                {running === 'validate' ? 'Validando…' : 'Validar'}
              </Button>
              <Button type="button" variant="outlined" disabled={busy} onClick={onPermissions}>
                {running === 'permissions' ? 'Verificando…' : 'Verificar permissões'}
              </Button>
              {connection.projects === 0 ? (
                <Button type="button" variant="outlined" disabled={busy} onClick={ask}>
                  {running === 'remove' ? 'Removendo…' : 'Remover'}
                </Button>
              ) : null}
            </div>
          )}
        </ConfirmGate>
      </SurfaceCard>

      <Drawer
        anchor="right"
        open={read !== null}
        onClose={() => setRead(null)}
        title={readTitle}
        description={
          read
            ? `${connection.name}${read.region ? ` · ${read.region}` : ''} · ${read.rows.length} ${read.rows.length === 1 ? 'item' : 'itens'}${read.truncated ? ' (havia mais)' : ''}`
            : undefined
        }
        closeLabel="Fechar a leitura"
      >
        {read ? (
          <div className={styles.readDrawer}>
            <CloudReadTable read={read} provider={provider} />
          </div>
        ) : null}
      </Drawer>
    </li>
  );
}
