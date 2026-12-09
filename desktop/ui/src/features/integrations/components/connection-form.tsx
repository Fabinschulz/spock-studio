import { ConfirmAction, FormSection, ProviderLogo, Radio, SecretField, StatusChip } from '@/shared/components';
import type { Connector, CredentialSource } from '@/shared/schema';
import { Button, KeyIcon, LoadingState, SecureLockIcon, ShieldCheckIcon, TextField } from '@mariliz/ui-kit';
import { useEffect, useRef, useState, type FormEvent } from 'react';

import { fieldProblem, guideFor, normalizeJiraSite } from '../domain/connector-guide';
import type { NewConnection } from '../service/integration-api';
import styles from './connection-form.module.scss';
import { GuidePanel } from './guide-panel';

interface ConnectionFormProps {
  connector: Connector;
  busy: boolean;
  /** O motivo da recusa da última tentativa de conectar, para aparecer onde a pessoa está olhando. */
  error: string | null;
  onSubmit: (input: NewConnection) => void;
  onCancel: () => void;
}

/** Os campos vêm do conector. A credencial só existe neste estado, até o envio. */
export function ConnectionForm({ connector, busy, error, onSubmit, onCancel }: ConnectionFormProps) {
  const [name, setName] = useState(connector.name);
  const [settings, setSettings] = useState<Record<string, string>>({});
  const [secret, setSecret] = useState('');
  // Só os conectores que o motor diz que leem o login de uma ferramenta oferecem a segunda forma.
  const [source, setSource] = useState<CredentialSource>('token');
  const cli = connector.cli;
  const viaCli = cli !== null && source === 'cli';
  // O token com escopos é o recomendado: quem já tem um token clássico escolhe o outro.
  const scopedOffer = connector.scopedToken;
  const [tokenKind, setTokenKind] = useState<'scoped' | 'classic'>('scoped');
  const scoped = scopedOffer !== null && !viaCli && tokenKind === 'scoped';
  // O erro de um campo só aparece depois que a pessoa sai dele: digitar um e-mail não grita a cada letra.
  const [touched, setTouched] = useState<Record<string, boolean>>({});
  // O motivo de uma recusa só é desta tela depois de uma tentativa dela: um erro antigo de outra ação não entra aqui.
  const [attempted, setAttempted] = useState(false);
  const [discarding, setDiscarding] = useState(false);
  const guide = guideFor(connector.provider, scoped);
  // O botão que abriu o formulário saiu da tela: o foco vai ao primeiro campo em vez de cair no <body>.
  const firstField = useRef<HTMLInputElement>(null);
  useEffect(() => firstField.current?.focus(), []);

  const problem = (field: string, value: string) =>
    touched[field] ? fieldProblem(connector.provider, field, value) : null;
  const valid = (field: string, value: string) =>
    value.trim().length > 0 && fieldProblem(connector.provider, field, value) === null;

  const complete =
    name.trim().length > 0 &&
    (viaCli ||
      (valid(connector.secret.name, secret) &&
        connector.settings.every((field) => valid(field.name, settings[field.name] ?? ''))));
  const dirty = name !== connector.name || secret !== '' || Object.values(settings).some((value) => value !== '');

  const submit = (event: FormEvent) => {
    event.preventDefault();
    // Um segundo envio enquanto o primeiro confere com o provedor criaria a conexão duas vezes.
    if (!complete || busy) return;
    setAttempted(true);
    if (viaCli) {
      onSubmit({ provider: connector.provider, name: name.trim(), credentialSource: 'cli' });
      return;
    }
    const normalized = Object.fromEntries(
      Object.entries(settings).map(([key, value]) => [
        key,
        connector.provider === 'jira' && key === 'site' ? normalizeJiraSite(value) : value.trim()
      ])
    );
    if (scopedOffer) normalized.accessMode = scoped ? 'scoped' : 'classic';
    onSubmit({ provider: connector.provider, name: name.trim(), settings: normalized, secret: secret.trim() });
  };

  const touch = (field: string) => setTouched((current) => ({ ...current, [field]: true }));
  const secretProblem = problem(connector.secret.name, secret);
  const cancel = () => (dirty ? setDiscarding(true) : onCancel());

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

        {cli ? (
          <fieldset className={styles.choices}>
            <legend>Como conectar</legend>
            <Radio
              name={`source-${connector.provider}`}
              value="token"
              checked={source === 'token'}
              disabled={busy}
              onChange={() => setSource('token')}
              label="Token de acesso"
            />
            <Radio
              name={`source-${connector.provider}`}
              value="cli"
              checked={source === 'cli'}
              disabled={busy}
              onChange={() => setSource('cli')}
              label={`Login do ${cli.label}`}
            />
          </fieldset>
        ) : null}

        {scopedOffer && !viaCli ? (
          <fieldset className={styles.choices}>
            <legend>Tipo de token</legend>
            <Radio
              name={`token-kind-${connector.provider}`}
              value="scoped"
              checked={tokenKind === 'scoped'}
              disabled={busy}
              onChange={() => setTokenKind('scoped')}
              label={`${scopedOffer.label} (recomendado)`}
            />
            <Radio
              name={`token-kind-${connector.provider}`}
              value="classic"
              checked={tokenKind === 'classic'}
              disabled={busy}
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
            disabled={busy}
            onChange={(event) => setName(event.target.value)}
            helperText="Como ela aparece para quem for vincular projetos."
          />
        </FormSection>

        {viaCli ? null : (
          <FormSection
            step={2}
            icon={KeyIcon}
            done={complete}
            title="Credenciais"
            description="Os dados da conta e o token de acesso. O token vai para o cofre; o resto fica na conexão."
          >
            {connector.settings.map((field) => {
              const message = problem(field.name, settings[field.name] ?? '');
              return (
                <TextField
                  key={field.name}
                  label={field.label}
                  fullWidth
                  value={settings[field.name] ?? ''}
                  disabled={busy}
                  error={message !== null}
                  onChange={(event) => setSettings((current) => ({ ...current, [field.name]: event.target.value }))}
                  onBlur={() => touch(field.name)}
                  helperText={message ?? field.hint}
                  slotProps={{ htmlInput: { spellCheck: false } }}
                />
              );
            })}
            <SecretField
              label={connector.secret.label}
              fullWidth
              value={secret}
              disabled={busy}
              error={secretProblem !== null}
              onChange={(event) => setSecret(event.target.value)}
              onBlur={() => touch(connector.secret.name)}
              helperText={secretProblem ?? connector.secret.hint}
            />
            <p className={styles.secure}>
              <SecureLockIcon sx={{ fontSize: 14 }} aria-hidden="true" />O token fica guardado de forma protegida, no
              cofre deste computador.
            </p>
            <p className={styles.hint}>{scoped ? scopedOffer.hint : connector.scopesNote}</p>
          </FormSection>
        )}

        <FormSection
          step={viaCli ? 2 : 3}
          icon={ShieldCheckIcon}
          title="Verificação da conexão"
          description={`Ao conectar, o Spock confere a credencial com ${connector.name} antes de guardar qualquer coisa.`}
        >
          {busy ? (
            <LoadingState>{`Conferindo com ${connector.name}…`}</LoadingState>
          ) : attempted && error ? (
            <p className={styles.failure} role="alert">
              {error}
            </p>
          ) : complete ? (
            <p className={styles.hint}>Tudo preenchido. Clique em Salvar conexão para conferir e guardar.</p>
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
        ) : (
          <div className={styles.actions}>
            <Button type="button" variant="text" color="inherit" disabled={busy} onClick={cancel}>
              Cancelar
            </Button>
            <Button type="submit" variant="contained" disabled={busy || !complete}>
              {busy ? 'Salvando…' : 'Salvar conexão'}
            </Button>
          </div>
        )}
      </div>

      <GuidePanel connector={connector} guide={guide} viaCli={viaCli} />
    </form>
  );
}
