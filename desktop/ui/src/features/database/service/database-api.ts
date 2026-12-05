import type { EngineClient } from '@/shared/api';
import {
  databaseCheckSchema,
  databaseListSchema,
  databaseQueryResponseSchema,
  databaseSavedSchema,
  databaseSchemaResponseSchema,
  type DatabaseCheck,
  type DatabaseOverview,
  type DatabaseQueryResult,
  type DatabaseSaved,
  type DatabaseSchemaResult
} from '@/shared/schema';

/** O que o formulário envia. A senha só existe aqui e no pedido: o motor a leva para o cofre e nunca a devolve. */
export interface DatabaseInput {
  id: string;
  engine: string;
  ssl: boolean;
  maxRows: number | null;
  /** Só no SQLite: o arquivo, a partir da pasta do projeto. Ele não tem endereço, usuário nem senha. */
  path?: string;
  host: string;
  port: number | null;
  database: string;
  user: string;
  password: string;
}

export async function readDatabases(client: EngineClient, projectId: string): Promise<DatabaseOverview> {
  const { overview } = await client.request('database.list', { projectId }, databaseListSchema);
  return overview;
}

export function saveDatabase(client: EngineClient, projectId: string, input: DatabaseInput): Promise<DatabaseSaved> {
  const common = {
    projectId,
    id: input.id,
    engine: input.engine,
    ssl: input.ssl,
    ...(input.maxRows === null ? {} : { maxRows: input.maxRows })
  };
  // O SQLite é um arquivo: nada de endereço, usuário nem senha no pedido.
  const specific =
    input.engine === 'sqlite'
      ? { path: input.path ?? '' }
      : {
          host: input.host,
          ...(input.port === null ? {} : { port: input.port }),
          database: input.database,
          user: input.user,
          password: input.password
        };
  return client.request('database.save', { ...common, ...specific }, databaseSavedSchema);
}

export async function removeDatabase(client: EngineClient, projectId: string, id: string): Promise<DatabaseOverview> {
  const { overview } = await client.request('database.remove', { projectId, id }, databaseListSchema);
  return overview;
}

/** Só abre a porta do endereço (ou confere se o arquivo do SQLite existe): não abre sessão no banco, então não diz se a senha está certa. */
export async function checkDatabase(client: EngineClient, projectId: string, id: string): Promise<DatabaseCheck> {
  const { check } = await client.request('database.check', { projectId, id }, databaseCheckSchema);
  return check;
}

export async function queryDatabase(
  client: EngineClient,
  projectId: string,
  id: string,
  sql: string
): Promise<DatabaseQueryResult> {
  const { query } = await client.request('database.query', { projectId, id, sql }, databaseQueryResponseSchema);
  return query;
}

export async function readDatabaseSchema(
  client: EngineClient,
  projectId: string,
  id: string
): Promise<DatabaseSchemaResult> {
  const { schema } = await client.request('database.schema', { projectId, id }, databaseSchemaResponseSchema);
  return schema;
}

/** O plano que o banco faria para a consulta, sem executá-la. */
export async function explainDatabase(
  client: EngineClient,
  projectId: string,
  id: string,
  sql: string
): Promise<DatabaseQueryResult> {
  const { query } = await client.request('database.explain', { projectId, id, sql }, databaseQueryResponseSchema);
  return query;
}
