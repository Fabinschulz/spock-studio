import { CatalogCard, ProviderLogo } from '@/shared/components';
import type { ProviderConnection } from '@/shared/schema';
import { Button, TextField } from '@mariliz/ui-kit';
import { useState } from 'react';

import { keySource, providerBlurb, readKey } from '../domain/provider-labels';
import type { Feedback } from '../hooks/use-model-settings';
import { useRefocus } from '../hooks/use-refocus';
import { ActionFeedback } from './action-feedback';
import styles from './connect-provider.module.scss';

interface ConnectProviderProps {
  /** Só os provedores que ainda não têm chave. */
  providers: readonly ProviderConnection[];
  busy: boolean;
  feedback: Feedback | null;
  onConnect: (provider: ProviderConnection, key: string, gateway?: string) => Promise<boolean>;
}

/** Um provedor por vez: cartão → (gateway allowlisted, se houver) → chave → conferência antes de guardar. */
export function ConnectProvider({ providers, busy, feedback, onConnect }: ConnectProviderProps) {
  const [chosenId, setChosenId] = useState<string | null>(null);
  const [gatewayId, setGatewayId] = useState<string | null>(null);
  const [text, setText] = useState('');
  const { target: field, after } = useRefocus<HTMLInputElement>(busy);
  const chosen = providers.find((provider) => provider.id === chosenId) ?? providers[0];
  if (!chosen) return null;
  const gateways = chosen.gateways ?? [];
  const gateway = gateways.find((entry) => entry.id === gatewayId) ?? gateways[0];
  const input = readKey(text);
  const needsGateway = gateways.length > 0;
  const ready = input.ready && (!needsGateway || Boolean(gateway));

  const connect = async () => {
    if (ready && (await after(onConnect(chosen, input.key, gateway?.id)))) setText('');
  };

  return (
    <div className={styles.connect}>
      <div className={styles.choice} role="group" aria-label="Qual provedor você usa?">
        <p className={styles.legend} id="connect-provider-legend">
          Qual provedor você usa?
        </p>
        <ul className={styles.grid} role="list" aria-labelledby="connect-provider-legend">
          {providers.map((provider) => (
            <CatalogCard
              key={provider.id}
              icon={<ProviderLogo provider={provider.id} />}
              title={provider.name}
              description={providerBlurb(provider.id)}
              selected={provider.id === chosen.id}
              onSelect={() => {
                if (!busy) {
                  setChosenId(provider.id);
                  setGatewayId(null);
                }
              }}
              badge={provider.id === chosen.id ? <span className={styles.selectedMark}>Selecionado</span> : undefined}
            />
          ))}
        </ul>
      </div>
      {needsGateway ? (
        <div className={styles.choice} role="group" aria-label="Qual destino OpenAI-compatible?">
          <p className={styles.legend} id="connect-gateway-legend">
            Qual destino da lista permitida?
          </p>
          <ul className={styles.grid} role="list" aria-labelledby="connect-gateway-legend">
            {gateways.map((entry) => (
              <CatalogCard
                key={entry.id}
                title={entry.name}
                description="API no formato OpenAI; host fixo na allowlist"
                selected={entry.id === gateway?.id}
                onSelect={() => {
                  if (!busy) setGatewayId(entry.id);
                }}
                badge={entry.id === gateway?.id ? <span className={styles.selectedMark}>Selecionado</span> : undefined}
              />
            ))}
          </ul>
        </div>
      ) : null}
      <p className={styles.hint}>
        {keySource(chosen.id)} A chave é como uma senha da sua conta, e o provedor pode cobrar pelo uso.
      </p>
      <TextField
        inputRef={field}
        label={`Chave de API (${gateway?.name ?? chosen.name})`}
        type="password"
        autoComplete="off"
        fullWidth
        value={text}
        disabled={busy}
        error={input.malformed}
        onChange={(event) => setText(event.target.value)}
        helperText={input.helper}
        slotProps={{ htmlInput: { spellCheck: false } }}
      />
      <div className={styles.actions}>
        <Button
          type="button"
          disabled={busy || !ready}
          aria-label={`Conferir e guardar a chave de ${gateway?.name ?? chosen.name}`}
          onClick={() => void connect()}
        >
          {busy ? 'Conferindo a chave…' : 'Conferir e guardar'}
        </Button>
        <p className={styles.hint}>
          {ready
            ? `O Spock Studio confere a chave com ${gateway?.name ?? chosen.name} antes de guardar.`
            : needsGateway && !gateway
              ? 'Escolha o destino da lista para continuar.'
              : 'Cole a chave para continuar.'}
        </p>
      </div>
      <ActionFeedback feedback={feedback} target={`provider:${chosen.id}`} />
    </div>
  );
}
