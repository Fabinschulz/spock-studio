import { ConfirmAction, Disclosure, InlineNotice, ProviderLogo, StatusChip, SurfaceCard } from '@/shared/components';
import { pathTo } from '@/shared/routing';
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
import type { OAuthState } from '../hooks/use-oauth-login';
import { ConnectionReachSummary } from './connection-reach';
import { Feedback } from './feedback';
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
  /** O login com a conta do provedor, que é um só por vez: este cartão só mostra o que é dele. */
  oauth: OAuthState;
  /** Entrar de novo com a conta: refaz só a autorização, e os vínculos e o histórico ficam. */
  onReauth: () => void;
  onCancelReauth: () => void;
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
  oauth,
  onReauth,
  onCancelReauth,
  onTest,
  onRotate,
  onDisconnect,
  onRemove,
  onManageLinks
}: IntegrationCardProps) {
  const [mode, setMode] = useState<Mode>('idle');
  const [secret, setSecret] = useState('');
  // Quando o vínculo não pode ser feito agora, o clique diz por quê e o que fazer, em vez de não mostrar nada.
  const [manageAsked, setManageAsked] = useState(false);
  const status = CONNECTION_STATUS[connection.status];
  const StatusIcon = STATUS_ICON[connection.status];
  const connected = connection.status !== 'disconnected';
  const providerLabel = connector?.name ?? connection.provider;
  // Numa conexão que usa o login de uma ferramenta não há credencial guardada nem para trocar: só se lê o login de novo.
  const viaCli = connection.credentialSource === 'cli';
  const cliLabel = connector?.cli?.label ?? 'login da ferramenta';
  // Entrou com a conta do provedor: não há credencial a trocar. Perdida a autorização, só entrar de novo resolve.
  const viaOAuth = connection.credentialSource === 'oauth';
  const needsLogin = viaOAuth && connection.status !== 'connected';
  const mine = oauth.connectionId === connection.id;
  const loginPending = oauth.phase !== 'idle';
  const loginError = mine && oauth.phase === 'idle' ? oauth.error : null;
  // O modo fica na conexão: um token com escopos é dito pelos escopos marcados, não pelo alcance da conta.
  const scopedToken = connection.settings.accessMode === 'scoped' ? (connector?.scopedToken ?? null) : null;
  const links = [...(reach?.projects ?? [])].sort(
    (a, b) => Number(b.projectId === projectId) - Number(a.projectId === projectId)
  );

  const manageBlocker: 'no-project' | 'not-connected' | null =
    projectId === null ? 'no-project' : connection.status !== 'connected' ? 'not-connected' : null;
  const manage = () => {
    setManageAsked(manageBlocker !== null);
    if (manageBlocker === null) onManageLinks();
  };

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
              {connection.health.label}
            </span>
          </StatusChip>
        </header>

        {/* O essencial à vista, sem abrir os detalhes: quando lê, quantos projetos dependem dela e como a conta está. */}
        <p className={styles.summary}>
          <span>
            {connection.lastSyncAt
              ? `Dados lidos em ${formatEngineDate(connection.lastSyncAt)}`
              : 'Nenhum dado lido ainda'}
          </span>
          <span>
            {connection.projects === 0
              ? 'Nenhum projeto vinculado'
              : connection.projects === 1
                ? '1 projeto vinculado'
                : `${connection.projects} projetos vinculados`}
          </span>
        </p>

        {notice ? <Feedback kind="success">{notice}</Feedback> : null}
        {connection.health.message ? (
          <p className={styles.error}>
            {connection.health.message} {connection.health.fix}
            {connection.lastError ? ` ()` : ''}
          </p>
        ) : null}

        {needsLogin ? (
          <p className={styles.muted}>
            Os vínculos dos projetos e o que já foi sincronizado continuam aqui. Entre de novo para voltar a ler.
          </p>
        ) : null}
        {mine && oauth.phase === 'waiting' ? (
          <p className={styles.muted} role="status">
            Aguardando você no navegador… Termine o login na página que abriu.
          </p>
        ) : null}
        {loginError ? (
          <p className={styles.error} role="alert">
            {loginError}
          </p>
        ) : null}

        {/* Conta, credencial e vínculos só decidem algo quando a conexão falhou: aí o cartão já abre com eles à vista. */}
        <Disclosure summary="Detalhes da conexão" defaultOpen={connection.status !== 'connected'}>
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
                    : viaOAuth
                      ? 'Autorização renovável da sua conta, guardada no cofre deste computador. Você a revoga em «Desconectar» ou na página de aplicativos conectados da conta do provedor.'
                      : 'Guardada no cofre deste computador.'}
                </dd>
                <dt>Permissões</dt>
                <dd>
                  {connection.scopes.length > 0
                    ? `Escopos: ${connection.scopes.join(', ')}`
                    : scopedToken
                      ? `${scopedToken.label}: ${scopedToken.scopes.join(', ')}.${
                          scopedToken.publishScopes.length > 0
                            ? ` Para publicar resultados de avaliação: ${scopedToken.publishScopes.join(', ')}.`
                            : ''
                        }`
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

          <ConnectionReachSummary connection={connection} connector={connector} reach={reach} />

          {viaCli || viaOAuth ? null : (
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
        </Disclosure>

        {mode === 'confirming-disconnect' ? (
          <ConfirmAction
            label={`Desconectar ${connection.name}`}
            confirmLabel={viaCli || viaOAuth ? 'Desconectar' : 'Apagar credencial'}
            busy={busy}
            onConfirm={() => {
              setMode('idle');
              onDisconnect();
            }}
            onCancel={() => setMode('idle')}
          >
            {viaCli
              ? 'O Spock deixa de usar o login do gh para esta conexão. O login do gh não é alterado. O que já foi sincronizado continua disponível, sem novas leituras.'
              : viaOAuth
                ? 'A autorização será revogada no provedor e apagada deste computador. O que já foi sincronizado continua disponível, sem novas leituras. Para voltar a ler, use «Entrar de novo».'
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
              : viaOAuth
                ? 'A conexão sai da lista e a autorização é revogada no provedor e apagada deste computador. Para usá-la de novo, será preciso entrar outra vez com a conta.'
                : 'A conexão sai da lista e a credencial é apagada deste computador. Para usá-la de novo, será preciso conectar outra vez, com uma credencial nova.'}
          </ConfirmAction>
        ) : null}

        {manageAsked && manageBlocker ? (
          <InlineNotice tone="info" title={`Antes de vincular ${connection.name}`} role="status">
            {manageBlocker === 'no-project' ? (
              <>
                <p>
                  O vínculo liga a conexão a um projeto, e nenhum projeto está aberto. Escolha uma pasta na Home e volte
                  aqui para indicar o recurso que ela pode ler.
                </p>
                <Button type="button" variant="outlined" size="small" href={pathTo('home')}>
                  Abrir a Home
                </Button>
              </>
            ) : needsLogin ? (
              'A autorização desta conta se perdeu. Use «Entrar de novo» e, com a conexão ativa, gerencie o vínculo.'
            ) : (
              'Esta conexão não está ativa. Use «Testar conexão» para ver o motivo e, com ela conectada, gerencie o vínculo.'
            )}
          </InlineNotice>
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
            <Button type="button" variant="outlined" disabled={busy} onClick={manage}>
              Gerenciar vínculo
            </Button>
            {needsLogin && mine && loginPending ? (
              <Button type="button" variant="outlined" onClick={onCancelReauth}>
                Cancelar o login
              </Button>
            ) : needsLogin ? (
              <Button type="button" variant="contained" disabled={busy || loginPending} onClick={onReauth}>
                Entrar de novo
              </Button>
            ) : null}
            {connected ? (
              <Button type="button" variant="contained" disabled={busy} onClick={onTest}>
                {running === 'test' ? 'Testando…' : 'Testar conexão'}
              </Button>
            ) : null}
          </div>
        ) : null}
      </SurfaceCard>
    </li>
  );
}
