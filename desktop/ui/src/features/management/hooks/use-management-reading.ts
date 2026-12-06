import type { IntegrationApi } from '@/features/integrations';
import { useAsyncResource } from '@/shared/hooks';
import type { Connector, ProjectForecast, ProjectIntegration, ProjectMetrics, ProjectRisks } from '@/shared/schema';
import { useCallback } from 'react';

import type { ManagementApi } from '../service/management-api';

export interface ManagementData {
  connectors: Connector[];
  integrations: ProjectIntegration[];
  metrics: ProjectMetrics;
  forecast: ProjectForecast;
  risks: ProjectRisks;
}

/**
 * As fontes do projeto são lidas uma vez, para a lista lateral dizer o que há em cada área e os painéis mostrarem o detalhe.
 * Trocar o período lê de novo: o resultado de outro período não fica na tela.
 */
export function useManagementReading(api: IntegrationApi, management: ManagementApi, projectId: string, weeks: number) {
  return useAsyncResource(
    useCallback(async (): Promise<ManagementData> => {
      const [catalog, integrations, metrics, forecast, risks] = await Promise.all([
        api.catalog(),
        api.integrations(projectId),
        management.metrics(projectId, weeks),
        management.forecast(projectId),
        management.risks(projectId)
      ]);
      return { connectors: catalog.connectors, integrations, metrics, forecast, risks };
    }, [api, management, projectId, weeks])
  );
}
