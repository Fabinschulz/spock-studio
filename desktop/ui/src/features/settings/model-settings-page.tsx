import type { EngineClient } from '@/shared/api';
import {
  Disclosure,
  EmptyState,
  ErrorState,
  FilterChip,
  FilterChipRow,
  FilterToolbar,
  LoadingState,
  Page,
  PageSection,
  Term
} from '@/shared/components';
import type { ProviderConnection } from '@/shared/schema';
import { useMemo, useState } from 'react';

import { BudgetsSection } from './components/budgets-section';
import { ConnectProvider } from './components/connect-provider';
import { LocalModelsSection } from './components/local-models-section';
import { ProviderRow } from './components/provider-row';
import { RestartEngine } from './components/restart-engine';
import { PurposesSection } from './components/purposes-section';
import { formatProvidersMeta } from './domain/provider-labels';
import { useModelSettings } from './hooks/use-model-settings';
import styles from './model-settings-page.module.scss';
import { createModelApi } from './service/model-api';

export function ModelSettingsPage({ client }: { client: EngineClient }) {
  const api = useMemo(() => createModelApi(client), [client]);
  const { connection, busy, loadError, reload, feedback, save, test, choose, setBudget, remove, setDefault } =
    useModelSettings(api);
  const [justConnected, setJustConnected] = useState<string | null>(null);
  const [panel, setPanel] = useState<'providers' | 'local' | 'purposes' | 'budgets'>('providers');

  const connected = connection?.providers.filter((provider) => provider.configured) ?? [];
  const missing = connection?.providers.filter((provider) => !provider.configured) ?? [];
  const total = connection?.providers.length ?? 0;

  const connect = async (provider: ProviderConnection, key: string, gateway?: string) => {
    const done = await save(provider.id, provider.name, key, gateway);
    if (done) setJustConnected(provider.id);
    return done;
  };

  const connectBlock = <ConnectProvider providers={missing} busy={busy} feedback={feedback} onConnect={connect} />;

  return (
    <Page
      title="Modelos de IA"
      meta={connection ? formatProvidersMeta(connected.length, total) : undefined}
      description={
        <>
          O <Term id="provider">provedor</Term> e o <Term id="model">modelo</Term> que respondem aos pedidos.
        </>
      }
      details={
        <>
          A <Term id="apiKey" /> fica só neste computador, fora do projeto. Guardar a chave de um provedor não mexe nas
          dos outros; ela é conferida com o provedor antes de ser guardada. O provedor padrão vale para tudo em que você
          não escolheu outro modelo. O limite de gasto por execução fica na seção de tetos.
        </>
      }
    >
      <FilterToolbar>
        <FilterChipRow aria-label="Áreas de modelos">
          <FilterChip label="Provedores" selected={panel === 'providers'} onClick={() => setPanel('providers')} />
          <FilterChip label="Modelos locais" selected={panel === 'local'} onClick={() => setPanel('local')} />
          <FilterChip label="Finalidades" selected={panel === 'purposes'} onClick={() => setPanel('purposes')} />
          <FilterChip label="Tetos" selected={panel === 'budgets'} onClick={() => setPanel('budgets')} />
        </FilterChipRow>
      </FilterToolbar>

      {connection && connected.length === 0 && panel === 'providers' ? (
        <EmptyState title="Nenhum modelo conectado">
          Leituras e verificações locais seguem funcionando. Com um provedor, o Spock explica análises, responde e
          planeja pedidos.
        </EmptyState>
      ) : null}

      {panel === 'providers' ? (
        <PageSection title="Provedores" description="Cada um tem a sua chave, guardada só neste computador.">
          {connection ? (
            <>
              {connected.length > 0 ? (
                <ul className={styles.providers}>
                  {connected.map((provider) => (
                    <ProviderRow
                      key={provider.id}
                      provider={provider}
                      busy={busy}
                      feedback={feedback}
                      announce={provider.id === justConnected}
                      onSave={(entry, key) => save(entry.id, entry.name, key)}
                      onTest={(entry) => test(entry.id, entry.name)}
                      onSetDefault={(entry) => setDefault(entry.id, entry.name)}
                      onRemove={(entry) => remove(entry.id, entry.name)}
                    />
                  ))}
                </ul>
              ) : (
                connectBlock
              )}
              {connected.length > 0 && missing.length > 0 ? (
                <Disclosure summary="Conectar outro provedor">{connectBlock}</Disclosure>
              ) : null}
            </>
          ) : loadError ? (
            <>
              <ErrorState onRetry={reload}>{loadError}</ErrorState>
              <RestartEngine onReady={reload} />
            </>
          ) : (
            <LoadingState>Lendo a configuração…</LoadingState>
          )}
        </PageSection>
      ) : null}

      {panel === 'local' ? <LocalModelsSection client={client} /> : null}

      {connection && panel === 'purposes' ? (
        <PurposesSection
          connection={connection}
          busy={busy}
          feedback={feedback}
          onChoose={(purpose, model) => choose(purpose.id, model, purpose.label)}
        />
      ) : null}

      {connection && panel === 'budgets' ? (
        <BudgetsSection
          connection={connection}
          busy={busy}
          feedback={feedback}
          onSave={(budget, tokens) => setBudget(budget.purpose, tokens, budget.label)}
        />
      ) : null}
    </Page>
  );
}
