import type { EngineClient } from '@/shared/api';
import {
  searchClearResultSchema,
  searchExecutionListSchema,
  searchExecutionResultEnvelopeSchema,
  searchPreferencesSchema,
  searchSummaryResultSchema,
  type SearchExecution,
  type SearchExecutionSummary,
  type SearchPreferences,
  type SearchSummary
} from '@/shared/schema';

/** Quantas buscas a lista da tela pede: o teto do motor, que é a retenção inteira. A tela filtra e pagina por cima delas. */
export const SEARCH_LIST_LIMIT = 300;

/** O fuso de quem lê, em minutos a leste de UTC: é por ele que o motor agrupa as buscas por dia. */
export const localUtcOffsetMinutes = (now: Date = new Date()): number => -now.getTimezoneOffset();

export interface SearchOverview {
  summary: SearchSummary;
  executions: SearchExecutionSummary[];
  preferences: SearchPreferences;
}

/** O que a área Busca mostra ao abrir: os números do que está guardado, as buscas e a preferência do projeto. */
export async function readSearchOverview(
  client: EngineClient,
  projectId: string,
  utcOffsetMinutes: number = localUtcOffsetMinutes()
): Promise<SearchOverview> {
  const [{ summary }, { executions }, preferences] = await Promise.all([
    client.request('search.executions.summary', { projectId, utcOffsetMinutes }, searchSummaryResultSchema),
    client.request('search.executions.list', { projectId, limit: SEARCH_LIST_LIMIT }, searchExecutionListSchema),
    client.request('search.preferences.get', { projectId }, searchPreferencesSchema)
  ]);
  return { summary, executions, preferences };
}

/** Uma busca inteira, com o que chegou e o rastro do índice. */
export async function readSearchExecution(
  client: EngineClient,
  projectId: string,
  executionId: string
): Promise<SearchExecution> {
  const { execution } = await client.request(
    'search.executions.get',
    { projectId, executionId },
    searchExecutionResultEnvelopeSchema
  );
  return execution;
}

export async function setKeepQueryText(
  client: EngineClient,
  projectId: string,
  keepQueryText: boolean
): Promise<SearchPreferences> {
  return client.request('search.preferences.set', { projectId, keepQueryText }, searchPreferencesSchema);
}

/** Apaga o histórico de buscas do projeto e devolve quantas saíram. A preferência fica. */
export async function clearSearchExecutions(client: EngineClient, projectId: string): Promise<number> {
  const { removed } = await client.request('search.executions.clear', { projectId }, searchClearResultSchema);
  return removed;
}
