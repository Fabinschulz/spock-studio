import { formatEngineDate } from '@/shared/utils';
import { ConfirmAction, Disclosure, StatusChip, SurfaceCard } from '@/shared/components';
import type { ProviderConnection } from '@/shared/schema';
import { Button, TextField } from '@mariliz/ui-kit';
import { useEffect, useId, useRef, useState } from 'react';

import { withNextStep } from '../domain/model-errors';
import { describeProviderState, protectionText, providerBlurb, readKey } from '../domain/provider-labels';
import type { Feedback } from '../hooks/use-model-settings';
import { useRefocus } from '../hooks/use-refocus';
import { ActionFeedback } from './action-feedback';
import styles from './provider-row.module.scss';

interface ProviderRowProps {
  provider: ProviderConnection;
  busy: boolean;
  feedback: Feedback | null;
  onSave: (provider: ProviderConnection, key: string) => Promise<boolean>;
  onTest: (provider: ProviderConnection) => Promise<boolean>;
  onSetDefault: (provider: ProviderConnection) => Promise<boolean>;
  onRemove: (provider: ProviderConnection) => Promise<boolean>;
  /** Acabou de ser conectado: o foco vem para o cartão, que é onde o resultado aparece. */
  announce?: boolean;
}

export function ProviderRow({
  provider,
  busy,
  feedback,
  onSave,
  onTest,
  onSetDefault,
  onRemove,
  announce = false
}: ProviderRowProps) {
  const inputId = useId();
  const { target: field, after } = useRefocus<HTMLInputElement>(busy);
  const [key, setKey] = useState('');
  const [removing, setRemoving] = useState(false);
  const [doing, setDoing] = useState<'save' | 'test' | 'default' | null>(null);
  // O botão que disparou a ação diz o que ela faz; os outros só ficam desabilitados.
  const track = (name: NonNullable<typeof doing>, action: Promise<boolean>) => {
    setDoing(name);
    return after(action).finally(() => setDoing(null));
  };
  const state = describeProviderState(provider.status);
  const protection = protectionText(provider.protection);
  const input = readKey(key);
  const heading = useRef<HTMLHeadingElement>(null);

  // Depois do foco que o bloco de conectar devolve ao próprio campo: o cartão novo é o que importa agora.
  useEffect(() => {
    if (!announce) return;
    const frame = requestAnimationFrame(() => heading.current?.focus());
    return () => cancelAnimationFrame(frame);
  }, [announce]);

  const save = async () => {
    if (input.ready && (await track('save', onSave(provider, input.key)))) setKey('');
  };

  const keyField = (
    <TextField
      id={inputId}
      inputRef={field}
      label={`Chave de API (${provider.name})`}
      type="password"
      autoComplete="off"
      fullWidth
      value={key}
      disabled={busy}
      error={input.malformed}
      onChange={(event) => setKey(event.target.value)}
      helperText={input.helper}
      slotProps={{ htmlInput: { spellCheck: false } }}
    />
  );

  return (
    <li>
      <SurfaceCard className={styles.provider}>
        <div className={styles.header}>
          <div className={styles.titles}>
            <h3 ref={heading} tabIndex={-1} className={styles.name}>
              {provider.name}
            </h3>
            <p className={styles.blurb}>{providerBlurb(provider.id)}</p>
          </div>
          <div className={styles.badges}>
            <StatusChip tone={state.tone}>{state.label}</StatusChip>
            {provider.isDefault ? <StatusChip tone="info">Padrão</StatusChip> : null}
          </div>
        </div>

        {provider.configured ? (
          <div className={styles.details}>
            <p className={styles.hint}>
              Modelo padrão: <span className={styles.mono}>{provider.model}</span>
              {provider.checkedAt
                ? ` · conferida ${formatEngineDate(provider.checkedAt)}`
                : ' · nunca conferida com o provedor'}
            </p>
            {protection ? <p className={styles.hint}>{protection}</p> : null}
            {provider.lastError ? (
              <p className={styles.error}>{withNextStep(provider.lastError.code, provider.lastError.message)}</p>
            ) : null}
          </div>
        ) : null}

        {provider.configured ? (
          <Disclosure summary={`Trocar a chave de ${provider.name}`}>
            {keyField}
            <div className={styles.actions}>
              <Button
                type="button"
                disabled={busy || !input.ready}
                aria-label={
                  doing === 'save' ? `Salvando a chave de ${provider.name}…` : `Trocar a chave de ${provider.name}`
                }
                onClick={() => void save()}
              >
                {doing === 'save' ? 'Salvando…' : 'Trocar chave'}
              </Button>
            </div>
          </Disclosure>
        ) : (
          <>
            {keyField}
            <div className={styles.actions}>
              <Button
                type="button"
                disabled={busy || !input.ready}
                aria-label={
                  doing === 'save' ? `Salvando a chave de ${provider.name}…` : `Salvar a chave de ${provider.name}`
                }
                onClick={() => void save()}
              >
                {doing === 'save' ? 'Salvando…' : 'Salvar chave'}
              </Button>
            </div>
          </>
        )}

        {provider.configured ? (
          <div className={styles.actions}>
            <Button
              type="button"
              variant="outlined"
              disabled={busy}
              aria-label={
                doing === 'test' ? `Conferindo… ${provider.name}` : `Conferir ${provider.name} com o provedor`
              }
              onClick={() => void track('test', onTest(provider))}
            >
              {doing === 'test' ? 'Conferindo…' : 'Conferir'}
            </Button>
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
              variant="outlined"
              disabled={busy || removing}
              aria-label={`Remover a chave de ${provider.name}`}
              onClick={() => setRemoving(true)}
            >
              Remover
            </Button>
          </div>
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
            O que usa {provider.name} (o Assistente, a pergunta ao portfólio e o modelo nos pedidos de engenharia,
            quando ele é o escolhido) para de funcionar até você salvar outra chave.
          </ConfirmAction>
        ) : null}
        <ActionFeedback feedback={feedback} target={`provider:${provider.id}`} />
      </SurfaceCard>
    </li>
  );
}
