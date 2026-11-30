import type { Connector } from '@/shared/schema';
import { Button, TextField } from '@mariliz/ui-kit';
import { useEffect, useRef, useState, type FormEvent } from 'react';

import styles from '../integrations-page.module.scss';
import type { NewConnection } from '../service/integration-api';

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
  // O botão que abriu o formulário saiu da tela: o foco vai ao primeiro campo em vez de cair no <body>.
  const firstField = useRef<HTMLInputElement>(null);
  useEffect(() => firstField.current?.focus(), []);

  const complete =
    name.trim().length > 0 &&
    secret.trim().length >= 8 &&
    connector.settings.every((field) => (settings[field.name] ?? '').trim().length > 0);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (complete) onSubmit({ provider: connector.provider, name: name.trim(), settings, secret: secret.trim() });
  };

  return (
    <form className={styles.form} aria-label={`Nova conexão com ${connector.name}`} onSubmit={submit}>
      <TextField
        label="Nome da conexão"
        inputRef={firstField}
        fullWidth
        value={name}
        disabled={busy}
        onChange={(event) => setName(event.target.value)}
        helperText="Como ela aparece para quem for vincular projetos."
      />
      {connector.settings.map((field) => (
        <TextField
          key={field.name}
          label={field.label}
          fullWidth
          value={settings[field.name] ?? ''}
          disabled={busy}
          onChange={(event) => setSettings((current) => ({ ...current, [field.name]: event.target.value }))}
          helperText={field.hint}
          slotProps={{ htmlInput: { spellCheck: false } }}
        />
      ))}
      <TextField
        label={connector.secret.label}
        type="password"
        autoComplete="off"
        fullWidth
        value={secret}
        disabled={busy}
        onChange={(event) => setSecret(event.target.value)}
        helperText={connector.secret.hint}
        slotProps={{ htmlInput: { spellCheck: false } }}
      />
      <p className={styles.hint}>{connector.scopesNote}</p>
      {complete ? null : (
        <p className={styles.hint}>
          Para conectar, preencha todos os campos; a credencial tem pelo menos 8 caracteres.
        </p>
      )}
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
