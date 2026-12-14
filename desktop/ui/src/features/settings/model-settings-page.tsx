import { AiWaysCard, useAiToolList } from '@/features/agents';
import type { EngineClient } from '@/shared/api';
import {
  EmptyPanel,
  ErrorState,
  FilterChip,
  FilterChipRow,
  FilterToolbar,
  Page,
  PageSection,
  SkeletonCards,
  Term
} from '@/shared/components';
import { paths } from '@/shared/routing';
import { PlugIcon } from '@mariliz/ui-kit';
import { useMemo, useState } from 'react';

import { BudgetsSection } from './components/budgets-section';
import { LocalModelsSection } from './components/local-models-section';
import { ProvidersSection } from './components/providers-section';
import { RestartEngine } from './components/restart-engine';
import { PurposesSection } from './components/purposes-section';
import { formatProvidersMeta } from './domain/provider-labels';
import { useModelSettings } from './hooks/use-model-settings';
import { createModelApi } from './service/model-api';

export function ModelSettingsPage({ client }: { client: EngineClient }) {
  const api = useMemo(() => createModelApi(client), [client]);
  const { connection, busy, loadError, reload, feedback, save, test, choose, setBudget, remove, setDefault } =
    useModelSettings(api);
  const [panel, setPanel] = useState<'providers' | 'local' | 'purposes' | 'budgets'>('providers');
  const tools = useAiToolList(client, true);

  const connected = connection?.providers.filter((provider) => provider.configured) ?? [];
  const total = connection?.providers.length ?? 0;

  return (
    <Page
      title="Modelos de IA"
      meta={
        connection ? `Inteligência · ${formatProvidersMeta(connected.length, total)}` : 'Inteligência'
      }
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
      <AiWaysCard
        modelConfigured={connection ? connected.length > 0 : null}
        tools={tools}
        keyTo={panel === 'providers' ? undefined : paths.connectionsModels}
        agentTo={paths.agentsIde}
      />

      <FilterToolbar>
        <FilterChipRow aria-label="Áreas de modelos">
          <FilterChip label="Provedores" selected={panel === 'providers'} onClick={() => setPanel('providers')} />
          <FilterChip label="Modelos locais" selected={panel === 'local'} onClick={() => setPanel('local')} />
          <FilterChip label="Finalidades" selected={panel === 'purposes'} onClick={() => setPanel('purposes')} />
          <FilterChip label="Tetos" selected={panel === 'budgets'} onClick={() => setPanel('budgets')} />
        </FilterChipRow>
      </FilterToolbar>

      {connection && connected.length === 0 && panel === 'providers' ? (
        <EmptyPanel compact icon={<PlugIcon />} title="Nenhum modelo conectado">
          Leituras e verificações locais seguem funcionando. Com um provedor, o Spock explica análises, responde e
          planeja pedidos. Escolha um provedor abaixo e cole a chave dele.
        </EmptyPanel>
      ) : null}

      {panel === 'providers' ? (
        <PageSection title="Provedores" description="Cada um tem a sua chave, guardada só neste computador.">
          {connection ? (
            <ProvidersSection
              providers={connection.providers}
              busy={busy}
              feedback={feedback}
              onSave={(provider, key, gateway) => save(provider.id, provider.name, key, gateway)}
              onTest={(provider) => test(provider.id, provider.name)}
              onSetDefault={(provider) => setDefault(provider.id, provider.name)}
              onRemove={(provider) => remove(provider.id, provider.name)}
            />
          ) : loadError ? (
            <>
              <ErrorState onRetry={reload}>{loadError}</ErrorState>
              <RestartEngine onReady={reload} />
            </>
          ) : (
            <SkeletonCards label="Lendo a configuração…" cards={4} />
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
