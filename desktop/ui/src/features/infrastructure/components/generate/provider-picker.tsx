import { ChoiceTiles, ProviderLogo } from '@/shared/components';
import type { IacProviderOptions } from '@/shared/schema';

import type { GenerateFlow } from '../../hooks/use-generate-flow';

/** O que muda de uma nuvem para outra no desenho, do que o motor anuncia; o nome do serviço fica no formulário. */
function capabilities(provider: IacProviderOptions) {
  return (
    <>
      <p>{provider.architectDraft ? 'Proposta pelo seu agente ou pela IA do Spock' : 'Proposta pelo seu agente'}</p>
      <p>{provider.costEstimate ? 'Estimativa de custo pela conexão' : 'Sem estimativa de custo por enquanto'}</p>
    </>
  );
}

/** A nuvem do desenho: trocar limpa conta e rede, que são da nuvem anterior, e põe os padrões da nova. */
export function ProviderPicker({ flow, providers }: { flow: GenerateFlow; providers: IacProviderOptions[] }) {
  return (
    <ChoiceTiles
      legend="Nuvem"
      hideLegend
      name="iac-generate-provider"
      value={flow.state.form.provider}
      disabled={flow.busy}
      options={providers.map((provider) => ({
        value: provider.id as typeof flow.state.form.provider,
        label: provider.label,
        icon: <ProviderLogo provider={provider.id} size="sm" />,
        description: capabilities(provider)
      }))}
      onChange={(id) => {
        const chosen = providers.find((provider) => provider.id === id);
        if (chosen) flow.dispatch({ type: 'provider', options: chosen });
      }}
    />
  );
}
