import type { Connector } from '@/shared/schema';
import { Button, TextField } from '@mariliz/ui-kit';
import { useEffect, useRef, useState, type FormEvent } from 'react';

import { fieldProblem, guideFor, normalizeJiraSite } from '../domain/connector-guide';
import styles from '../integrations-page.module.scss';
import type { NewConnection } from '../service/integration-api';
import { ConnectorGuide } from './connector-guide';

interface ConnectionFormProps {
  connector: Connector;
  busy: boolean;
  onSubmit: (input: NewConnection) => void;
  onCancel: () => void;
}

/** Os campos vêm do conector. A credencial só existe neste estado, até o envio. */
export function ConnectionForm({ connector, busy, onSubmit, onCancel }: ConnectionFormProps) {
  const [name, setName] = useState(connector.name);
  const [settings, setSettings] = useState<Record<string, string>>({});
  const [secret, setSecret] = useState('');
  // O erro de um campo só aparece depois que a pessoa sai dele: digitar um e-mail não grita a cada letra.
  const [touched, setTouched] = useState<Record<string, boolean>>({});
  const guide = guideFor(connector.provider);
  // O botão que abriu o formulário saiu da tela: o foco vai ao primeiro campo em vez de cair no <body>.
  const firstField = useRef<HTMLInputElement>(null);
  useEffect(() => firstField.current?.focus(), []);

  const problem = (field: string, value: string) =>
    touched[field] ? fieldProblem(connector.provider, field, value) : null;
  const valid = (field: string, value: string) =>
    value.trim().length > 0 && fieldProblem(connector.provider, field, value) === null;

  const complete =
    name.trim().length > 0 &&
    valid(connector.secret.name, secret) &&
    connector.settings.every((field) => valid(field.name, settings[field.name] ?? ''));

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (!complete) return;
    const normalized = Object.fromEntries(
      Object.entries(settings).map(([key, value]) => [
        key,
        connector.provider === 'jira' && key === 'site' ? normalizeJiraSite(value) : value.trim()
      ])
    );
    onSubmit({ provider: connector.provider, name: name.trim(), settings: normalized, secret: secret.trim() });
  };

  const touch = (field: string) => setTouched((current) => ({ ...current, [field]: true }));
  const secretProblem = problem(connector.secret.name, secret);

  return (
    <form className={styles.form} aria-label={`Nova conexão com ${connector.name}`} onSubmit={submit}>
      {guide ? <ConnectorGuide guide={guide} /> : null}
      <TextField
        label="Nome da conexão"
        inputRef={firstField}
        fullWidth
        value={name}
        disabled={busy}
        onChange={(event) => setName(event.target.value)}
        helperText="Como ela aparece para quem for vincular projetos."
      />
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
      <TextField
        label={connector.secret.label}
        type="password"
        autoComplete="off"
        fullWidth
        value={secret}
        disabled={busy}
        error={secretProblem !== null}
        onChange={(event) => setSecret(event.target.value)}
        onBlur={() => touch(connector.secret.name)}
        helperText={secretProblem ?? connector.secret.hint}
        slotProps={{ htmlInput: { spellCheck: false } }}
      />
      <p className={styles.hint}>{connector.scopesNote}</p>
      {complete ? null : <p className={styles.hint}>Para conectar, preencha todos os campos acima.</p>}
      <div className={styles.actions}>
        <Button type="submit" variant="contained" disabled={busy || !complete}>
          {busy ? 'Conectando…' : 'Conectar'}
        </Button>
        <Button type="button" variant="outlined" disabled={busy} onClick={onCancel}>
          Cancelar
        </Button>
      </div>
    </form>
  );
}
