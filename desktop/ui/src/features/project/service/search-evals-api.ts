import type { EngineClient } from '@/shared/api';
import {
  searchClearResultSchema,
  searchEvalDatasetResultSchema,
  searchEvalRunListSchema,
  searchEvalRunResultSchema,
  type SearchEvalDataset,
  type SearchEvalRun,
  type SearchEvalRunSummary
} from '@/shared/schema';

export interface SearchEvalsOverview {
  dataset: SearchEvalDataset;
  runs: SearchEvalRunSummary[];
  /** Quantas medições o motor guarda por projeto. */
  retention: number;
  /** A medição mais recente, inteira. Nula quando o projeto nunca foi medido. */
  latest: SearchEvalRun | null;
}

/** O que o bloco de qualidade mostra ao abrir: o gabarito como está no projeto agora e as medições guardadas. */
export async function readSearchEvals(client: EngineClient, projectId: string): Promise<SearchEvalsOverview> {
  const [{ dataset }, { runs, retention }] = await Promise.all([
    client.request('search.evals.dataset', { projectId }, searchEvalDatasetResultSchema),
    client.request('search.evals.runs.list', { projectId }, searchEvalRunListSchema)
  ]);
  const latest = runs[0] ? await readSearchEvalRun(client, projectId, runs[0].id) : null;
  return { dataset, runs, retention, latest };
}

export async function readSearchEvalRun(
  client: EngineClient,
  projectId: string,
  runId: string
): Promise<SearchEvalRun> {
  const { run } = await client.request('search.evals.runs.get', { projectId, runId }, searchEvalRunResultSchema);
  return run;
}

/** Roda cada pergunta do gabarito pela busca do projeto e grava a medição. Não entra no histórico de buscas. */
export async function measureSearchEvals(client: EngineClient, projectId: string): Promise<SearchEvalRun> {
  const { run } = await client.request('search.evals.run', { projectId }, searchEvalRunResultSchema);
  return run;
}

/** Apaga as medições guardadas do projeto e devolve quantas saíram. O gabarito, que é do projeto, fica. */
export async function clearSearchEvals(client: EngineClient, projectId: string): Promise<number> {
  const { removed } = await client.request('search.evals.clear', { projectId }, searchClearResultSchema);
  return removed;
}
