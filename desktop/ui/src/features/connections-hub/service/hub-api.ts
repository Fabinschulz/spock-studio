import { createCloudApi } from '@/features/cloud';
import { createIntegrationApi } from '@/features/integrations';
import { createModelApi } from '@/features/settings';
import type { EngineClient } from '@/shared/api';

import type { HubKind, HubSources } from '../domain/hub-entry';

export interface HubSnapshot {
  sources: HubSources;
  /** As fontes que o motor não respondeu: a tela diz quais faltam, em vez de mostrá-las como vazias. */
  unavailable: HubKind[];
}

export interface HubApi {
  load(): Promise<HubSnapshot>;
  /** Confere no provedor: leitura, nunca altera a conexão além de registrar o resultado. */
  recheck(target: { kind: HubKind; id: string }): Promise<void>;
}

/** O hub só junta o que as três telas já leem; nenhum método novo no motor. */
export function createHubApi(client: EngineClient): HubApi {
  const integrations = createIntegrationApi(client);
  const cloud = createCloudApi(client);
  const models = createModelApi(client);

  return {
    async load() {
      const [services, clouds, modelConnection] = await Promise.allSettled([
        Promise.all([integrations.catalog(), integrations.connections()]),
        Promise.all([cloud.catalog(), cloud.connections()]),
        models.connection()
      ]);
      const unavailable: HubKind[] = [];
      if (services.status === 'rejected') unavailable.push('service');
      if (clouds.status === 'rejected') unavailable.push('cloud');
      if (modelConnection.status === 'rejected') unavailable.push('model');
      // Com as três fora, não há hub a mostrar: quem chama trata como falha de leitura.
      if (unavailable.length === 3) throw services.status === 'rejected' ? services.reason : new Error('sem resposta');

      return {
        sources: {
          services:
            services.status === 'fulfilled'
              ? { connectors: services.value[0].connectors, connections: services.value[1] }
              : null,
          cloud: clouds.status === 'fulfilled' ? { providers: clouds.value[0], connections: clouds.value[1] } : null,
          models: modelConnection.status === 'fulfilled' ? modelConnection.value : null
        },
        unavailable
      };
    },

    async recheck({ kind, id }) {
      if (kind === 'service') await integrations.test(id);
      else if (kind === 'cloud') await cloud.validate(id);
      else await models.test(id);
    }
  };
}
