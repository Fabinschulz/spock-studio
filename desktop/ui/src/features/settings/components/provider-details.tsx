import { ConfirmAction, Disclosure, SecretField } from '@/shared/components';
import type { ProviderConnection } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button, SeverityErrorIcon } from '@mariliz/ui-kit';
import { useState } from 'react';

import { withNextStep } from '../domain/model-errors';
import { protectionText, readKey } from '../domain/provider-labels';
import { useRefocus } from '../hooks/use-refocus';
import styles from './provider-details.module.scss';

interface ProviderDetailsProps {
  provider: ProviderConnection;
  busy: boolean;
  onReplaceKey: (provider: ProviderConnection, key: string) => Promise<boolean>;
  onTest: (provider: ProviderConnection) => Promise<boolean>;
  onSetDefault: (provider: ProviderConnection) => Promise<boolean>;
  onRemove: (provider: ProviderConnection) => Promise<boolean>;
}

type Doing = 'save' | 'test' | 'default';

/** Um provedor com chave: o que está guardado, o que se pode fazer com ele e, recolhido, como trocar a chave. */
export function ProviderDetails({
  provider,
  busy,
  onReplaceKey,
  onTest,
  onSetDefault,
  onRemove
}: ProviderDetailsProps) {
  const { target: field, after } = useRefocus<HTMLInputElement>(busy);
  const [key, setKey] = useState('');
  const [removing, setRemoving] = useState(false);
  const [doing, setDoing] = useState<Doing | null>(null);
  const input = readKey(key);
  const protection = protectionText(provider.protection);

  // O botão que disparou a ação diz o que ela faz; os outros só ficam desabilitados.
  const track = (name: Doing, action: Promise<boolean>) => {
    setDoing(name);
    return after(action).finally(() => setDoing(null));
  };

  const replaceKey = async () => {
    if (input.ready && (await track('save', onReplaceKey(provider, input.key)))) setKey('');
  };

  return (
    <div className={styles.details}>
      <dl className={styles.facts}>
        <dt>Modelo padrão</dt>
        <dd className={styles.mono}>{provider.model}</dd>
        <dt>Última conferência</dt>
        <dd>{provider.checkedAt ? formatEngineDate(provider.checkedAt) : 'Nunca conferida com o provedor'}</dd>
        {protection ? (
          <>
            <dt>Chave</dt>
            <dd>{protection}</dd>
          </>
        ) : null}
      </dl>

      {provider.lastError ? (
        <p className={styles.error}>
          <SeverityErrorIcon sx={{ fontSize: 16 }} aria-hidden="true" className={styles.errorIcon} />
          {withNextStep(provider.lastError.code, provider.lastError.message)}
        </p>
      ) : null}

      {removing ? (
        <ConfirmAction
          label={`Remover a chave de ${provider.name}`}
          confirmLabel="Remover chave"
          busy={busy}
          onConfirm={() => {
            setRemoving(false);
            void after(onRemove(provider));
          }}
          onCancel={() => setRemoving(false)}
        >
          O que usa {provider.name} (o Assistente, a pergunta ao portfólio e o modelo nos pedidos de engenharia, quando
          ele é o escolhido) para de funcionar até você salvar outra chave.
        </ConfirmAction>
      ) : (
        <div className={styles.actions}>
          <span className={styles.destructive}>
            <Button
              type="button"
              variant="text"
              color="error"
              disabled={busy}
              aria-label={`Remover a chave de ${provider.name}`}
              onClick={() => setRemoving(true)}
            >
              Remover
            </Button>
          </span>
          {provider.isDefault ? null : (
            <Button
              type="button"
              variant="outlined"
              disabled={busy}
              aria-label={
                doing === 'default'
                  ? `Definindo… ${provider.name} como padrão`
                  : `Tornar ${provider.name} o provedor padrão`
              }
              onClick={() => void track('default', onSetDefault(provider))}
            >
              {doing === 'default' ? 'Definindo…' : 'Tornar padrão'}
            </Button>
          )}
          <Button
            type="button"
            variant="contained"
            disabled={busy}
            aria-label={
              doing === 'test' ? `Testando a conexão com ${provider.name}…` : `Testar a conexão com ${provider.name}`
            }
            onClick={() => void track('test', onTest(provider))}
          >
            {doing === 'test' ? 'Testando…' : 'Testar conexão'}
          </Button>
        </div>
      )}

      <Disclosure summary={`Trocar a chave de ${provider.name}`}>
        <form
          className={styles.replace}
          noValidate
          onSubmit={(event) => {
            event.preventDefault();
            if (!busy) void replaceKey();
          }}
        >
          <SecretField
            inputRef={field}
            label={`Chave de API (${provider.name})`}
            fullWidth
            value={key}
            disabled={busy}
            error={input.malformed}
            onChange={(event) => setKey(event.target.value)}
            helperText={input.helper}
          />
          <div className={styles.actions}>
            <Button
              type="submit"
              variant="outlined"
              disabled={busy || !input.ready}
              aria-label={
                doing === 'save' ? `Salvando a chave de ${provider.name}…` : `Trocar a chave de ${provider.name}`
              }
            >
              {doing === 'save' ? 'Salvando…' : 'Trocar chave'}
            </Button>
          </div>
        </form>
      </Disclosure>
    </div>
  );
}
