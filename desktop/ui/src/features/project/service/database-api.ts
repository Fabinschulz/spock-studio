import type { EngineClient } from '@/shared/api';
import {
  databaseCheckSchema,
  databaseListSchema,
  databaseSavedSchema,
  type DatabaseCheck,
  type DatabaseOverview,
  type DatabaseSaved
} from '@/shared/schema';

/** O que o formulário envia. A senha só existe aqui e no pedido: o motor a leva para o cofre e nunca a devolve. */
export interface DatabaseInput {
  id: string;
  engine: string;
  ssl: boolean;
  maxRows: number | null;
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
  return client.request(
    'database.save',
    {
      projectId,
      id: input.id,
      engine: input.engine,
      ssl: input.ssl,
      ...(input.maxRows === null ? {} : { maxRows: input.maxRows }),
      host: input.host,
      ...(input.port === null ? {} : { port: input.port }),
      database: input.database,
      user: input.user,
      password: input.password
    },
    databaseSavedSchema
  );
}

export async function removeDatabase(client: EngineClient, projectId: string, id: string): Promise<DatabaseOverview> {
  const { overview } = await client.request('database.remove', { projectId, id }, databaseListSchema);
  return overview;
}

/** Só abre a porta do endereço: não abre sessão no banco, então não diz se a senha está certa. */
export async function checkDatabase(client: EngineClient, projectId: string, id: string): Promise<DatabaseCheck> {
  const { check } = await client.request('database.check', { projectId, id }, databaseCheckSchema);
  return check;
}
