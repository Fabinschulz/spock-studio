import { OptionCard, OptionCardGroup, SecretField } from '@/shared/components';
import type { ProviderConnection } from '@/shared/schema';
import { Button, KeyIcon, SecureLockIcon } from '@mariliz/ui-kit';
import { useState } from 'react';

import { keySource, readKey } from '../domain/provider-labels';
import { useRefocus } from '../hooks/use-refocus';
import styles from './provider-connect-form.module.scss';

interface ProviderConnectFormProps {
  provider: ProviderConnection;
  busy: boolean;
  onConnect: (provider: ProviderConnection, key: string, gateway?: string) => Promise<boolean>;
}

/** Um provedor sem chave: (destino, se houver) → chave → conferência com o provedor antes de guardar. */
export function ProviderConnectForm({ provider, busy, onConnect }: ProviderConnectFormProps) {
  const [gatewayId, setGatewayId] = useState<string | null>(null);
  const [text, setText] = useState('');
  const { target: field, after } = useRefocus<HTMLInputElement>(busy);
  const gateways = provider.gateways ?? [];
  const gateway = gateways.find((entry) => entry.id === gatewayId) ?? gateways[0];
  const needsGateway = gateways.length > 0;
  const input = readKey(text);
  const ready = input.ready && (!needsGateway || Boolean(gateway));
  const target = gateway?.name ?? provider.name;

  const connect = async () => {
    if (ready && !busy && (await after(onConnect(provider, input.key, gateway?.id)))) setText('');
  };

  // Um formulário de verdade: Enter no campo da chave faz o mesmo que o botão.
  return (
    <form
      className={styles.form}
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        void connect();
      }}
    >
      {needsGateway ? (
        <OptionCardGroup legend="Qual destino da lista permitida?" disabled={busy}>
          {gateways.map((entry) => (
            <OptionCard
              key={entry.id}
              name={`gateway-${provider.id}`}
              value={entry.id}
              checked={entry.id === gateway?.id}
              onSelect={setGatewayId}
              title={entry.name}
              description="API no formato OpenAI; host fixo na allowlist"
            />
          ))}
        </OptionCardGroup>
      ) : null}

      <div className={styles.guide}>
        <KeyIcon sx={{ fontSize: 18 }} aria-hidden="true" className={styles.guideIcon} />
        <div className={styles.guideText}>
          <p className={styles.guideLead}>{keySource(provider.id)}</p>
          <p className={styles.hint}>A chave é como uma senha da sua conta, e o provedor pode cobrar pelo uso.</p>
        </div>
      </div>

      <SecretField
        inputRef={field}
        label={`Chave de API (${target})`}
        fullWidth
        value={text}
        disabled={busy}
        error={input.malformed}
        onChange={(event) => setText(event.target.value)}
        helperText={input.helper}
      />

      <div className={styles.actions}>
        <p className={styles.hint}>
          {ready ? (
            `O Spock Studio confere a chave com ${target} antes de guardar.`
          ) : needsGateway && !gateway ? (
            'Escolha o destino da lista para continuar.'
          ) : (
            <span className={styles.secure}>
              <SecureLockIcon sx={{ fontSize: 14 }} aria-hidden="true" />
              Cole a chave para continuar.
            </span>
          )}
        </p>
        <Button
          type="submit"
          variant="contained"
          disabled={busy || !ready}
          aria-label={`Conferir e guardar a chave de ${target}`}
        >
          {busy ? 'Conferindo a chave…' : 'Conferir e guardar'}
        </Button>
      </div>
    </form>
  );
}
