import type { EngineClient } from '@/shared/api';
import {
  repositoryCatalogResultSchema,
  repositoryPrepareResultSchema,
  repositoryResolveResultSchema,
  type BaseBranchOptions,
  type GitHubCatalog,
  type PreparationOutcome,
  type RepositoryResolution
} from '@/shared/schema';

/** O que a leitura do projeto devolve: o repositório e, com a pasta pronta, as branches que podem servir de base. */
export interface RepositoryReading {
  resolution: RepositoryResolution;
  bases: BaseBranchOptions | null;
}

/** O que a pessoa já decidiu sobre o repositório e a base; cada campo vazio deixa o motor escolher pela regra dele. */
export interface RepositoryChoices {
  projectId?: string;
  url?: string;
  hint?: string;
  baseBranch?: string;
  baseSource?: 'remote' | 'local';
}

/**
 * O que a pessoa pediu só para esta preparação: baixar os submódulos e/ou os arquivos do Git LFS. Fica fora de
 * `RepositoryChoices` de propósito, porque não é lembrado entre preparações. Omitido ou falso, o motor não baixa.
 */
export interface PrepareOptions {
  submodules?: boolean;
  lfs?: boolean;
}

function target(choices: RepositoryChoices): Record<string, unknown> {
  const params: Record<string, unknown> = {};
  for (const key of ['projectId', 'url', 'hint', 'baseBranch', 'baseSource'] as const) {
    if (choices[key]) params[key] = choices[key];
  }
  return params;
}

/** Só lê: diz qual repositório a tarefa usaria e em que estado ele está. Não cria nada e não usa a rede. */
export async function resolveRepository(client: EngineClient, choices: RepositoryChoices): Promise<RepositoryReading> {
  const { projectId, url, hint } = choices;
  const result = await client.request('repo.resolve', target({ projectId, url, hint }), repositoryResolveResultSchema);
  return { resolution: result.resolution, bases: result.bases ?? null };
}

/**
 * Cria (ou retoma) o ambiente isolado da tarefa. Repetir com a mesma branch devolve o mesmo ambiente. `submodules` e `lfs`
 * só vão na chamada quando verdadeiros: a chave não é enviada quando a pessoa não pediu.
 */
export async function prepareRepository(
  client: EngineClient,
  branch: string,
  brief: string,
  choices: RepositoryChoices,
  options: PrepareOptions = {}
): Promise<PreparationOutcome> {
  const params: Record<string, unknown> = { ...target(choices), branch, brief };
  if (options.submodules) params.submodules = true;
  if (options.lfs) params.lfs = true;
  return (await client.request('repo.prepare', params, repositoryPrepareResultSchema)).outcome;
}

/** Os repositórios do GitHub que a conexão da pessoa alcança, ordenados pelo que combina com o texto. */
export async function listGitHubRepositories(client: EngineClient, query: string): Promise<GitHubCatalog> {
  return (
    await client.request('repo.catalog', query.trim() ? { query: query.trim() } : {}, repositoryCatalogResultSchema)
  ).catalog;
}
