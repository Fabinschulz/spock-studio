import { ConfirmAction, FormSection, ProviderLogo, Radio, SecretField, StatusChip } from '@/shared/components';
import type { Connector, CredentialSource } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button, KeyIcon, LoadingState, SecureLockIcon, ShieldCheckIcon, TextField } from '@mariliz/ui-kit';
import { useEffect, useRef, useState, type FormEvent } from 'react';

import { fieldProblem, guideFor, normalizeJiraSite } from '../domain/connector-guide';
import type { OAuthState } from '../hooks/use-oauth-login';
import type { NewConnection, NewOAuthLogin } from '../service/integration-api';
import styles from './connection-form.module.scss';
import { revealAtEyeLevel } from './feedback';
import { GuidePanel } from './guide-panel';

interface ConnectionFormProps {
  connector: Connector;
  busy: boolean;
  /** O motivo da recusa da última tentativa de conectar, para aparecer onde a pessoa está olhando. */
  error: string | null;
  /** O login com a conta do provedor, que vive fora do formulário: a espera pelo navegador dura minutos. */
  oauth: OAuthState;
  onSubmit: (input: NewConnection) => void;
  onOAuthBegin: (input: NewOAuthLogin) => void;
  onOAuthCancel: () => void;
  onCancel: () => void;
}

/** Os campos vêm do conector. A credencial só existe neste estado, até o envio. */
export function ConnectionForm({
  connector,
  busy,
  error,
  oauth,
  onSubmit,
  onOAuthBegin,
  onOAuthCancel,
  onCancel
}: ConnectionFormProps) {
  const [name, setName] = useState(connector.name);
  const [settings, setSettings] = useState<Record<string, string>>({});
  const [secret, setSecret] = useState('');
  // Só os conectores que o motor diz que leem o login de uma ferramenta, ou que entram pela conta, oferecem outra forma.
  const [source, setSource] = useState<CredentialSource>('token');
  const cli = connector.cli;
  const oauthOffer = connector.oauth;
  const viaCli = cli !== null && source === 'cli';
  const viaOAuth = oauthOffer !== null && source === 'oauth';
  // O token com escopos é o recomendado: quem já tem um token clássico escolhe o outro.
  const scopedOffer = connector.scopedToken;
  const [tokenKind, setTokenKind] = useState<'scoped' | 'classic'>('scoped');
  const scoped = scopedOffer !== null && !viaCli && !viaOAuth && tokenKind === 'scoped';
  // O erro de um campo só aparece depois que a pessoa sai dele: digitar um e-mail não grita a cada letra.
  const [touched, setTouched] = useState<Record<string, boolean>>({});
  // O motivo de uma recusa só é desta tela depois de uma tentativa dela: um erro antigo de outra ação não entra aqui.
  const [attempted, setAttempted] = useState(false);
  const [discarding, setDiscarding] = useState(false);
  const guide = guideFor(connector.provider, scoped);
  // O botão que abriu o formulário saiu da tela: o foco vai ao primeiro campo em vez de cair no <body>.
  const firstField = useRef<HTMLInputElement>(null);
  useEffect(() => firstField.current?.focus(), []);
  // O botão de enviar fica no fim de um formulário longo: o aviso do que acontece sobe até o olhar de quem clicou.
  const banner = useRef<HTMLDivElement>(null);

  // Enquanto o login espera o navegador, nada do formulário muda: o que a pessoa preencheu é o que o motor está usando.
  // Um login de uma conexão que já existe (no cartão dela) não é deste formulário, mas também não deixa começar outro.
  const loggingIn = oauth.phase !== 'idle' && oauth.connectionId === null;
  const locked = busy || oauth.phase !== 'idle';
  const fields = viaOAuth ? oauthOffer.settings : connector.settings;

  const problem = (field: string, value: string) =>
    touched[field] ? fieldProblem(connector.provider, field, value) : null;
  const valid = (field: string, value: string) =>
    value.trim().length > 0 && fieldProblem(connector.provider, field, value) === null;

  const fieldsValid = fields.every((field) => valid(field.name, settings[field.name] ?? ''));
  const complete =
    name.trim().length > 0 &&
    (viaCli || (viaOAuth ? fieldsValid : valid(connector.secret.name, secret) && fieldsValid));
  const dirty = name !== connector.name || secret !== '' || Object.values(settings).some((value) => value !== '');

  const normalizedSettings = () =>
    Object.fromEntries(
      fields.map((field) => {
        const value = settings[field.name] ?? '';
        return [
          field.name,
          connector.provider === 'jira' && field.name === 'site' ? normalizeJiraSite(value) : value.trim()
        ];
      })
    );

  const submit = (event: FormEvent) => {
    event.preventDefault();
    // Um segundo envio enquanto o primeiro confere com o provedor criaria a conexão duas vezes.
    if (!complete || locked) return;
    setAttempted(true);
    if (viaCli) {
      onSubmit({ provider: connector.provider, name: name.trim(), credentialSource: 'cli' });
      return;
    }
    if (viaOAuth) {
      onOAuthBegin({ provider: connector.provider, name: name.trim(), settings: normalizedSettings() });
      return;
    }
    const normalized = normalizedSettings();
    if (scopedOffer) normalized.accessMode = scoped ? 'scoped' : 'classic';
    onSubmit({ provider: connector.provider, name: name.trim(), settings: normalized, secret: secret.trim() });
  };

  const touch = (field: string) => setTouched((current) => ({ ...current, [field]: true }));
  const secretProblem = problem(connector.secret.name, secret);
  const cancel = () => (dirty ? setDiscarding(true) : onCancel());
  // O motivo de um login que falhou numa conexão existente é do cartão dela, não deste formulário.
  const failure = viaOAuth ? (oauth.connectionId === null ? oauth.error : null) : attempted && error ? error : null;
  const submitLabel = viaOAuth ? oauthOffer.label : busy ? 'Salvando…' : 'Salvar conexão';
  const accountStep = viaCli ? null : 2;
  const progress = loggingIn ? oauth.phase : busy ? 'busy' : failure;
  useEffect(() => {
    if (progress) revealAtEyeLevel(banner.current);
  }, [progress]);

  return (
    <form className={styles.form} aria-label={`Nova conexão com ${connector.name}`} onSubmit={submit}>
      <div className={styles.main}>
        <header className={styles.intro}>
          <ProviderLogo provider={connector.provider} />
          <div>
            <h3 className={styles.heading}>{`Conectar ${connector.name}`}</h3>
            <p className={styles.lead}>{guide?.summary ?? 'Conecte esta ferramenta.'}</p>
          </div>
          <StatusChip tone="success">
            <span className={styles.secure}>
              <SecureLockIcon sx={{ fontSize: 14 }} aria-hidden="true" />
              Configuração segura
            </span>
          </StatusChip>
        </header>

        {loggingIn || busy || failure ? (
          <div
            ref={banner}
            className={`${styles.banner} ${failure && !loggingIn && !busy ? styles.bannerDanger : ''}`}
            role={failure && !loggingIn && !busy ? 'alert' : 'status'}
          >
            {loggingIn && oauth.phase === 'waiting' ? (
              <>
                <div className={styles.bannerText}>
                  <span className={styles.bannerTitle}>Aguardando você no navegador…</span>
                  <p className={styles.hint}>
                    Termine o login na página que abriu. O Spock espera até{' '}
                    {oauth.expiresAt ? formatEngineDate(oauth.expiresAt) : 'alguns minutos'}.
                  </p>
                </div>
                <Button type="button" variant="outlined" color="inherit" onClick={onOAuthCancel}>
                  Cancelar o login
                </Button>
              </>
            ) : loggingIn ? (
              <>
                <LoadingState>Abrindo o navegador…</LoadingState>
                <Button type="button" variant="outlined" color="inherit" onClick={onOAuthCancel}>
                  Cancelar o login
                </Button>
              </>
            ) : busy ? (
              <LoadingState>{`Conferindo com ${connector.name}…`}</LoadingState>
            ) : (
              <p className={styles.failure}>{failure}</p>
            )}
          </div>
        ) : null}

        {cli || oauthOffer ? (
          <fieldset className={styles.choices}>
            <legend>Como conectar</legend>
            {oauthOffer ? (
              <Radio
                name={`source-${connector.provider}`}
                value="oauth"
                checked={source === 'oauth'}
                disabled={locked}
                onChange={() => setSource('oauth')}
                label={oauthOffer.label}
              />
            ) : null}
            <Radio
              name={`source-${connector.provider}`}
              value="token"
              checked={source === 'token'}
              disabled={locked}
              onChange={() => setSource('token')}
              label={oauthOffer ? 'Token de acesso colado aqui' : 'Token de acesso'}
            />
            {cli ? (
              <Radio
                name={`source-${connector.provider}`}
                value="cli"
                checked={source === 'cli'}
                disabled={locked}
                onChange={() => setSource('cli')}
                label={`Login do ${cli.label}`}
              />
            ) : null}
          </fieldset>
        ) : null}

        {scopedOffer && !viaCli && !viaOAuth ? (
          <fieldset className={styles.choices}>
            <legend>Tipo de token</legend>
            <Radio
              name={`token-kind-${connector.provider}`}
              value="scoped"
              checked={tokenKind === 'scoped'}
              disabled={locked}
              onChange={() => setTokenKind('scoped')}
              label={`${scopedOffer.label} (recomendado)`}
            />
            <Radio
              name={`token-kind-${connector.provider}`}
              value="classic"
              checked={tokenKind === 'classic'}
              disabled={locked}
              onChange={() => setTokenKind('classic')}
              label="Token clássico"
            />
          </fieldset>
        ) : null}

        <FormSection
          step={1}
          done={name.trim().length > 0}
          title="Identificação"
          description="O nome com que a conexão aparece na lista e no vínculo dos projetos."
        >
          <TextField
            label="Nome da conexão"
            inputRef={firstField}
            fullWidth
            value={name}
            disabled={locked}
            onChange={(event) => setName(event.target.value)}
            helperText="Como ela aparece para quem for vincular projetos."
          />
        </FormSection>

        {accountStep === null ? null : (
          <FormSection
            step={accountStep}
            icon={KeyIcon}
            done={complete}
            title={viaOAuth ? 'Conta' : 'Credenciais'}
            description={
              viaOAuth
                ? 'Você entra pelo navegador: o Spock não pede nem guarda a sua senha.'
                : 'Os dados da conta e o token de acesso. O token vai para o cofre; o resto fica na conexão.'
            }
          >
            {fields.map((field) => {
              const message = problem(field.name, settings[field.name] ?? '');
              return (
                <TextField
                  key={field.name}
                  label={field.label}
                  fullWidth
                  value={settings[field.name] ?? ''}
                  disabled={locked}
                  error={message !== null}
                  onChange={(event) => setSettings((current) => ({ ...current, [field.name]: event.target.value }))}
                  onBlur={() => touch(field.name)}
                  helperText={message ?? field.hint}
                  slotProps={{ htmlInput: { spellCheck: false } }}
                />
              );
            })}
            {viaOAuth ? (
              <>
                <p className={styles.secure}>
                  <SecureLockIcon sx={{ fontSize: 14 }} aria-hidden="true" />A autorização renovável fica guardada de
                  forma protegida, no cofre deste computador.
                </p>
                <p className={styles.hint}>{oauthOffer.hint}</p>
                {oauthOffer.limits.length > 0 ? (
                  <div className={styles.limits}>
                    <p className={styles.hint}>Este acesso tem limites:</p>
                    <ul>
                      {oauthOffer.limits.map((limit) => (
                        <li key={limit}>{limit}</li>
                      ))}
                    </ul>
                  </div>
                ) : null}
              </>
            ) : (
              <>
                <SecretField
                  label={connector.secret.label}
                  fullWidth
                  value={secret}
                  disabled={locked}
                  error={secretProblem !== null}
                  onChange={(event) => setSecret(event.target.value)}
                  onBlur={() => touch(connector.secret.name)}
                  helperText={secretProblem ?? connector.secret.hint}
                />
                <p className={styles.secure}>
                  <SecureLockIcon sx={{ fontSize: 14 }} aria-hidden="true" />O token fica guardado de forma protegida,
                  no cofre deste computador.
                </p>
                <p className={styles.hint}>{scoped ? scopedOffer.hint : connector.scopesNote}</p>
              </>
            )}
          </FormSection>
        )}

        <FormSection
          step={viaCli ? 2 : 3}
          icon={ShieldCheckIcon}
          title="Verificação da conexão"
          description={`Ao conectar, o Spock confere a credencial com ${connector.name} antes de guardar qualquer coisa.`}
        >
          {loggingIn || busy || failure ? (
            <p className={styles.hint}>O andamento aparece no topo deste formulário.</p>
          ) : complete ? (
            <p className={styles.hint}>
              {viaOAuth
                ? `Tudo preenchido. Clique em ${oauthOffer.label} para continuar no navegador.`
                : 'Tudo preenchido. Clique em Salvar conexão para conferir e guardar.'}
            </p>
          ) : (
            <p className={styles.hint}>
              {viaCli ? 'Para conectar, dê um nome à conexão.' : 'Para conectar, preencha todos os campos acima.'}
            </p>
          )}
        </FormSection>

        {discarding ? (
          <ConfirmAction
            label={`Descartar a conexão com ${connector.name}`}
            confirmLabel="Descartar"
            cancelLabel="Continuar editando"
            onConfirm={onCancel}
            onCancel={() => setDiscarding(false)}
          >
            O que foi preenchido não foi salvo e será perdido.
          </ConfirmAction>
        ) : loggingIn ? null : (
          <div className={styles.actions}>
            <Button type="button" variant="text" color="inherit" disabled={busy} onClick={cancel}>
              Cancelar
            </Button>
            <Button type="submit" variant="contained" disabled={busy || !complete}>
              {submitLabel}
            </Button>
          </div>
        )}
      </div>

      <GuidePanel connector={connector} guide={guide} viaCli={viaCli} viaOAuth={viaOAuth} />
    </form>
  );
}
