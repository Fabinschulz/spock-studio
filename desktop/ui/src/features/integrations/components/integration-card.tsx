import { ConfirmAction, Disclosure, ProviderLogo, StatusChip, SuccessState, SurfaceCard } from '@/shared/components';
import type { Connection, ConnectionReach, Connector } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import {
  Button,
  CheckCircleIcon,
  GitBranchIcon,
  SeverityErrorIcon,
  SeverityWarningIcon,
  TextField
} from '@mariliz/ui-kit';
import { useState, type FormEvent } from 'react';

import { splitResource } from '../domain/catalog-view';
import { CONNECTION_STATUS } from '../domain/labels';
import { ConnectionReachSummary } from './connection-reach';
import styles from './integration-card.module.scss';

interface IntegrationCardProps {
  connection: Connection;
  connector: Connector | undefined;
  /** Nulo quando o motor não conseguiu dizer. */
  reach: ConnectionReach | null;
  /** O projeto aberto: os vínculos dele vêm primeiro e levam a marca "Neste projeto". */
  projectId: string | null;
  busy: boolean;
  /** A ação desta conexão que está rodando, para o botão dela dizer o que faz. */
  running?: string | null;
  notice?: string | null;
  onTest: () => void;
  /** Devolve verdadeiro quando o provedor aceitou a nova credencial. */
  onRotate: (secret: string) => Promise<boolean>;
  onDisconnect: () => void;
  onRemove: () => void;
  /** Leva à seção em que o vínculo do projeto é criado, ajustado ou desfeito. */
  onManageLinks: () => void;
}

type Mode = 'idle' | 'confirming-disconnect' | 'confirming-remove';

const STATUS_ICON = {
  connected: CheckCircleIcon,
  error: SeverityErrorIcon,
  disconnected: SeverityWarningIcon
} as const;

/** Um serviço conectado, em blocos: quem é, com que conta entra, o que está vinculado e o que se pode fazer. */
export function IntegrationCard({
  connection,
  connector,
  reach,
  projectId,
  busy,
  running = null,
  notice,
  onTest,
  onRotate,
  onDisconnect,
  onRemove,
  onManageLinks
}: IntegrationCardProps) {
  const [mode, setMode] = useState<Mode>('idle');
  const [secret, setSecret] = useState('');
  const status = CONNECTION_STATUS[connection.status];
  const StatusIcon = STATUS_ICON[connection.status];
  const connected = connection.status !== 'disconnected';
  const providerLabel = connector?.name ?? connection.provider;
  // Numa conexão que usa o login de uma ferramenta não há credencial guardada nem para trocar: só se lê o login de novo.
  const viaCli = connection.credentialSource === 'cli';
  const cliLabel = connector?.cli?.label ?? 'login da ferramenta';
  // O modo fica na conexão: um token com escopos é dito pelos escopos marcados, não pelo alcance da conta.
  const scopedToken = connection.settings.accessMode === 'scoped' ? (connector?.scopedToken ?? null) : null;
  const links = [...(reach?.projects ?? [])].sort(
    (a, b) => Number(b.projectId === projectId) - Number(a.projectId === projectId)
  );

  const rotate = async (event: FormEvent) => {
    event.preventDefault();
    if (secret.trim().length < 8) return;
    if (await onRotate(secret.trim())) setSecret('');
  };

  return (
    <li>
      <SurfaceCard className={styles.card} aria-label={connection.name}>
        <header className={styles.header}>
          <ProviderLogo provider={connection.provider} />
          <div className={styles.titles}>
            <h3 className={styles.name}>{connection.name}</h3>
            <p className={styles.blurb}>
              {providerLabel} · {connection.account}
            </p>
          </div>
          <StatusChip tone={status.tone}>
            <span className={styles.status}>
              <StatusIcon sx={{ fontSize: 14 }} aria-hidden="true" />
              {status.label}
            </span>
          </StatusChip>
        </header>

        <div className={styles.blocks}>
          <section className={styles.block} aria-label="Conta">
            <h4 className={styles.blockTitle}>Conta</h4>
            <dl className={styles.facts}>
              <dt>Conta conectada</dt>
              <dd className={styles.account}>{connection.account}</dd>
              <dt>Credencial</dt>
              <dd>
                {viaCli
                  ? `${cliLabel} deste computador, lida a cada uso. O Spock não guarda o token.`
                  : 'Guardada no cofre deste computador.'}
              </dd>
              <dt>Permissões</dt>
              <dd>
                {connection.scopes.length > 0
                  ? `Escopos: ${connection.scopes.join(', ')}`
                  : scopedToken
                    ? `${scopedToken.label}: ${scopedToken.scopes.join(', ')}.`
                    : (connector?.scopesNote ?? 'O provedor não informa escopos.')}
              </dd>
              <dt>Conferida</dt>
              <dd>{formatEngineDate(connection.checkedAt)}</dd>
            </dl>
          </section>

          <section className={styles.block} aria-label="Vínculos">
            <h4 className={styles.blockTitle}>Vínculos</h4>
            {reach === null ? (
              <p className={styles.muted}>Os vínculos não puderam ser lidos agora.</p>
            ) : links.length === 0 ? (
              <p className={styles.muted}>Nenhum projeto vinculado.</p>
            ) : (
              <ul className={styles.links}>
                {links.map((link) => {
                  const { owner, name } = splitResource(link.resourceName);
                  return (
                    <li key={`${link.projectId}:${link.resource}`} className={styles.link}>
                      <GitBranchIcon sx={{ fontSize: 18 }} aria-hidden="true" className={styles.linkIcon} />
                      <span className={styles.linkText}>
                        <span className={styles.resource}>
                          {owner ? <span className={styles.owner}>{owner}/</span> : null}
                          {name}
                        </span>
                        <span className={styles.muted}>
                          {link.dataKinds.map((kind) => kind.label).join(', ')}
                          {link.projectId === projectId ? ' · Neste projeto' : null}
                        </span>
                      </span>
                    </li>
                  );
                })}
              </ul>
            )}
          </section>
        </div>

        {connection.lastError ? (
          <p className={styles.error}>
            {connection.lastError.message} ({formatEngineDate(connection.lastError.at)})
          </p>
        ) : null}

        <ConnectionReachSummary connection={connection} connector={connector} reach={reach} />

        {viaCli ? null : (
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
        )}

        {mode === 'confirming-disconnect' ? (
          <ConfirmAction
            label={`Desconectar ${connection.name}`}
            confirmLabel={viaCli ? 'Desconectar' : 'Apagar credencial'}
            busy={busy}
            onConfirm={() => {
              setMode('idle');
              onDisconnect();
            }}
            onCancel={() => setMode('idle')}
          >
            {viaCli
              ? 'O Spock deixa de usar o login do gh para esta conexão. O login do gh não é alterado. O que já foi sincronizado continua disponível, sem novas leituras.'
              : 'A credencial será apagada deste computador. O que já foi sincronizado continua disponível, sem novas leituras.'}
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
            {viaCli
              ? 'A conexão sai da lista. O login do gh não é alterado. Para usá-la de novo, será preciso conectar outra vez.'
              : 'A conexão sai da lista e a credencial é apagada deste computador. Para usá-la de novo, será preciso conectar outra vez, com uma credencial nova.'}
          </ConfirmAction>
        ) : null}

        {mode === 'idle' ? (
          <div className={styles.actions}>
            <span className={styles.destructive}>
              {connected ? (
                <Button
                  type="button"
                  variant="text"
                  color="error"
                  disabled={busy}
                  onClick={() => setMode('confirming-disconnect')}
                >
                  {running === 'disconnect' ? 'Desconectando…' : 'Desconectar'}
                </Button>
              ) : null}
              {connection.projects === 0 ? (
                <Button
                  type="button"
                  variant="text"
                  color="error"
                  disabled={busy}
                  onClick={() => setMode('confirming-remove')}
                >
                  Remover
                </Button>
              ) : null}
            </span>
            {viaCli ? (
              <Button type="button" variant="outlined" disabled={busy} onClick={() => void onRotate('')}>
                {running === 'rotate' ? 'Lendo o login…' : 'Ler o login do gh de novo'}
              </Button>
            ) : null}
            <Button type="button" variant="outlined" disabled={busy} onClick={onManageLinks}>
              Gerenciar vínculo
            </Button>
            {connected ? (
              <Button type="button" variant="contained" disabled={busy} onClick={onTest}>
                {running === 'test' ? 'Testando…' : 'Testar conexão'}
              </Button>
            ) : null}
          </div>
        ) : null}

        {notice ? <SuccessState>{notice}</SuccessState> : null}
      </SurfaceCard>
    </li>
  );
}
