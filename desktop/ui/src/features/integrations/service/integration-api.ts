import type { EngineClient } from '@/shared/api';
import {
  connectionListSchema,
  connectionReachListSchema,
  connectionResultSchema,
  integrationCatalogSchema,
  integrationListSchema,
  integrationResultSchema,
  OAUTH_COMPLETED_EVENT,
  oauthCancelSchema,
  oauthCompletedDataSchema,
  oauthLoginSchema,
  removedSchema,
  syncHistorySchema,
  syncEventDataSchema,
  syncResultSchema,
  SYNC_EVENT_TYPES,
  type Connection,
  type ConnectionReach,
  type IdeLevel,
  type IntegrationCatalog,
  type OAuthCompleted,
  type OAuthLogin,
  type ProjectIntegration,
  type SyncEvent,
  type SyncExecution
} from '@/shared/schema';

/** Com `credentialSource: 'cli'` não há credencial a enviar: o motor lê o login da ferramenta. */
export type NewConnection =
  | { provider: string; name: string; settings: Record<string, string>; secret: string; credentialSource?: 'token' }
  | { provider: string; name: string; credentialSource: 'cli' };
/**
 * O login com a conta do provedor não envia credencial: o motor abre a espera e a pessoa entra no navegador. Com `connectionId`,
 * refaz a autorização de uma conexão que já existe (vínculos e histórico ficam).
 */
export type NewOAuthLogin =
  { provider: string; name: string; settings: Record<string, string> } | { provider: string; connectionId: string };
export type NewLink = { projectId: string; connectionId: string; resource: string; dataKinds: string[] };
export type ScopeChange = {
  projectId: string;
  integrationId: string;
  dataKinds?: string[];
  feedsKnowledge?: boolean;
  ide?: IdeLevel;
  trackProgress?: boolean;
};

/** A credencial vai para o motor e nunca volta. */
export type IntegrationApi = {
  catalog(): Promise<IntegrationCatalog>;
  connections(): Promise<Connection[]>;
  reach(): Promise<ConnectionReach[]>;
  connect(input: NewConnection): Promise<Connection>;
  test(connectionId: string): Promise<Connection>;
  rotate(connectionId: string, secret: string): Promise<Connection>;
  disconnect(connectionId: string): Promise<Connection>;
  remove(connectionId: string): Promise<void>;
  /** Devolve o endereço de autorização; o término chega por `onOAuthCompleted`. */
  beginOAuth(input: NewOAuthLogin): Promise<OAuthLogin>;
  /** Idempotente: um login que já terminou não é erro. */
  cancelOAuth(loginId: string): Promise<void>;
  /** Devolve como parar de ouvir. */
  onOAuthCompleted(handler: (completed: OAuthCompleted) => void): Promise<() => void>;
  integrations(projectId: string): Promise<ProjectIntegration[]>;
  link(input: NewLink): Promise<ProjectIntegration>;
  configure(input: ScopeChange): Promise<ProjectIntegration>;
  unlink(projectId: string, integrationId: string): Promise<void>;
  sync(projectId: string, integrationId: string): Promise<SyncExecution>;
  history(projectId: string, integrationId: string): Promise<SyncExecution[]>;
  /** Devolve como parar de ouvir. */
  onSyncEvent(handler: (event: SyncEvent) => void): Promise<() => void>;
};

export function createIntegrationApi(client: EngineClient): IntegrationApi {
  const connection = (method: 'connection.test' | 'connection.disconnect', connectionId: string) =>
    client.request(method, { connectionId }, connectionResultSchema).then((result) => result.connection);

  return {
    catalog: () => client.request('integration.catalog', {}, integrationCatalogSchema),
    connections: () => client.request('connection.list', {}, connectionListSchema).then((r) => r.connections),
    reach: () => client.request('connection.reach', {}, connectionReachListSchema).then((r) => r.connections),
    connect: (input) => client.request('connection.create', input, connectionResultSchema).then((r) => r.connection),
    test: (connectionId) => connection('connection.test', connectionId),
    rotate: (connectionId, secret) =>
      client.request('connection.rotate', { connectionId, secret }, connectionResultSchema).then((r) => r.connection),
    disconnect: (connectionId) => connection('connection.disconnect', connectionId),
    remove: async (connectionId) => {
      await client.request('connection.remove', { connectionId }, removedSchema);
    },
    beginOAuth: (input) => client.request('connection.oauth.begin', input, oauthLoginSchema).then((r) => r.login),
    cancelOAuth: async (loginId) => {
      await client.request('connection.oauth.cancel', { loginId }, oauthCancelSchema);
    },
    onOAuthCompleted: (handler) =>
      client.onEvent((event) => {
        if (event.type !== OAUTH_COMPLETED_EVENT) return;
        // Fora do formato é desvio de contrato: ignorado, e o prazo do login na tela cobre o que ele traria.
        const data = oauthCompletedDataSchema.safeParse(event.data);
        if (data.success) handler(data.data);
      }),
    integrations: (projectId) =>
      client.request('integration.list', { projectId }, integrationListSchema).then((r) => r.integrations),
    link: (input) => client.request('integration.link', input, integrationResultSchema).then((r) => r.integration),
    configure: (input) =>
      client.request('integration.configure', input, integrationResultSchema).then((r) => r.integration),
    unlink: async (projectId, integrationId) => {
      await client.request('integration.unlink', { projectId, integrationId }, removedSchema);
    },
    sync: (projectId, integrationId) =>
      client.request('integration.sync', { projectId, integrationId }, syncResultSchema).then((r) => r.sync),
    history: (projectId, integrationId) =>
      client.request('integration.history', { projectId, integrationId }, syncHistorySchema).then((r) => r.syncs),
    onSyncEvent: (handler) =>
      client.onEvent((event) => {
        const type = SYNC_EVENT_TYPES.find((known) => known === event.type);
        if (!type) return;
        // Um aviso fora do formato é desvio de contrato: ignorado, e a leitura de fallback da tela cobre o que ele traria.
        const data = syncEventDataSchema.safeParse(event.data);
        if (data.success) handler({ type, syncId: event.runId, data: data.data });
      })
  };
}
