import { OptionCard, OptionCardGroup, ProviderLogo, StatusChip, SurfaceCard } from '@/shared/components';
import type { ProviderConnection } from '@/shared/schema';
import { useEffect, useRef, useState } from 'react';

import { describeProviderState, providerBlurb } from '../domain/provider-labels';
import type { Feedback } from '../hooks/use-model-settings';
import { ActionFeedback } from './action-feedback';
import { ProviderConnectForm } from './provider-connect-form';
import { ProviderDetails } from './provider-details';
import styles from './providers-section.module.scss';

interface ProvidersSectionProps {
  providers: readonly ProviderConnection[];
  busy: boolean;
  feedback: Feedback | null;
  /** Guarda a chave (conferida com o provedor antes) e devolve se o provedor a aceitou. */
  onSave: (provider: ProviderConnection, key: string, gateway?: string) => Promise<boolean>;
  onTest: (provider: ProviderConnection) => Promise<boolean>;
  onSetDefault: (provider: ProviderConnection) => Promise<boolean>;
  onRemove: (provider: ProviderConnection) => Promise<boolean>;
}

/** Os provedores em cartões, com o estado de cada um; o do cartão escolhido abre logo abaixo, pronto para configurar. */
export function ProvidersSection({
  providers,
  busy,
  feedback,
  onSave,
  onTest,
  onSetDefault,
  onRemove
}: ProvidersSectionProps) {
  const [chosenId, setChosenId] = useState<string | null>(null);
  const [justConnected, setJustConnected] = useState<string | null>(null);
  // Sem escolha, abre o que já está em uso (o padrão); sem nenhum, o primeiro da lista.
  const chosen =
    providers.find((provider) => provider.id === chosenId) ??
    providers.find((provider) => provider.isDefault) ??
    providers.find((provider) => provider.configured) ??
    providers[0];
  if (!chosen) return null;

  const connect = async (provider: ProviderConnection, key: string, gateway?: string) => {
    const done = await onSave(provider, key, gateway);
    if (done) setJustConnected(provider.id);
    return done;
  };

  return (
    <div className={styles.section}>
      <OptionCardGroup legend="Qual provedor você usa?" hideLegend disabled={busy}>
        {providers.map((provider) => {
          const state = describeProviderState(provider.status);
          return (
            <OptionCard
              key={provider.id}
              name="provedor"
              value={provider.id}
              checked={provider.id === chosen.id}
              onSelect={setChosenId}
              icon={<ProviderLogo provider={provider.id} />}
              title={provider.name}
              description={providerBlurb(provider.id)}
              status={
                <>
                  <StatusChip tone={state.tone}>{state.label}</StatusChip>
                  {provider.isDefault ? <StatusChip tone="info">Padrão</StatusChip> : null}
                </>
              }
            />
          );
        })}
      </OptionCardGroup>

      <ProviderPanel
        key={chosen.id}
        provider={chosen}
        busy={busy}
        feedback={feedback}
        announce={chosen.id === justConnected}
        onConnect={connect}
        onReplaceKey={(provider, key) => onSave(provider, key)}
        onTest={onTest}
        onSetDefault={onSetDefault}
        onRemove={onRemove}
      />
    </div>
  );
}

interface ProviderPanelProps {
  provider: ProviderConnection;
  busy: boolean;
  feedback: Feedback | null;
  /** Acabou de ser conectado: o foco vem para o painel, que é onde o resultado aparece. */
  announce: boolean;
  onConnect: ProvidersSectionProps['onSave'];
  onReplaceKey: (provider: ProviderConnection, key: string) => Promise<boolean>;
  onTest: ProvidersSectionProps['onTest'];
  onSetDefault: ProvidersSectionProps['onSetDefault'];
  onRemove: ProvidersSectionProps['onRemove'];
}

function ProviderPanel({
  provider,
  busy,
  feedback,
  announce,
  onConnect,
  onReplaceKey,
  ...actions
}: ProviderPanelProps) {
  const heading = useRef<HTMLHeadingElement>(null);

  useEffect(() => {
    if (!announce) return;
    const frame = requestAnimationFrame(() => heading.current?.focus());
    return () => cancelAnimationFrame(frame);
  }, [announce]);

  return (
    <SurfaceCard as="section" aria-label={`Conexão com ${provider.name}`} className={styles.panel}>
      <header className={styles.header}>
        <ProviderLogo provider={provider.id} />
        <div className={styles.titles}>
          <h3 ref={heading} tabIndex={-1} className={styles.name}>
            {provider.name}
          </h3>
          <p className={styles.blurb}>
            {provider.configured ? 'Conexão deste computador' : 'Ainda sem chave: conecte para usar os modelos dele'}
          </p>
        </div>
      </header>

      {provider.configured ? (
        <ProviderDetails provider={provider} busy={busy} onReplaceKey={onReplaceKey} {...actions} />
      ) : (
        <ProviderConnectForm provider={provider} busy={busy} onConnect={onConnect} />
      )}

      <ActionFeedback feedback={feedback} target={`provider:${provider.id}`} />
    </SurfaceCard>
  );
}
