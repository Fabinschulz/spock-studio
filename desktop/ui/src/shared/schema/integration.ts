import { z } from 'zod';

const connectorFieldSchema = z.object({ name: z.string(), label: z.string(), hint: z.string() });

/** O que o motor diz sobre um conector: é dele que a interface tira campos e rótulos, sem conhecer o provedor. */
/** Quanto de uma fonte chega às IDEs conectadas: nada, números e datas, mais os metadados de cada item, mais a descrição. */
export const ideLevelSchema = z.enum(['none', 'summary', 'items', 'full']);
export type IdeLevel = z.infer<typeof ideLevelSchema>;

export const connectorSchema = z.object({
  provider: z.string(),
  name: z.string(),
  version: z.string(),
  settings: z.array(connectorFieldSchema),
  secret: connectorFieldSchema,
  resource: connectorFieldSchema,
  dataKinds: z.array(z.object({ id: z.string(), label: z.string() })),
  scopesNote: z.string(),
  /** O que o conector pode fazer no provedor: `read` (só lê) ou `write` (altera dados). */
  impact: z.string(),
  /** Nulo quando o conector só se conecta com uma credencial colada; senão, a ferramenta de linha de comando cujo login ele pode usar. */
  cli: z.object({ label: z.string(), hint: z.string() }).nullable(),
  /** Nulo quando o provedor só tem um tipo de token; senão, o token com escopos, que a pessoa escolhe ao lado do clássico. */
  scopedToken: z
    .object({
      label: z.string(),
      hint: z.string(),
      scopes: z.array(z.string()),
      /** Os escopos a mais, só para publicar no provedor (comentar, abrir defeito). Vazio quando o conector não escreve. */
      publishScopes: z
        .array(z.string())
        .nullish()
        .transform((value) => value ?? [])
    })
    .nullable(),
  /**
   * Nulo quando o conector não entra pela conta do provedor. `settings` são os campos que esse acesso pede (não há credencial a
   * colar) e `limits` o que ele não entrega, dito antes de a pessoa escolher.
   */
  oauth: z
    .object({
      label: z.string(),
      hint: z.string(),
      settings: z.array(connectorFieldSchema),
      scopes: z.array(z.string()),
      limits: z.array(z.string())
    })
    .nullable()
});

export const integrationCatalogSchema = z.object({
  vaultAvailable: z.boolean(),
  /** Como o cofre do sistema se chama para a pessoa (Windows, Chaveiro do macOS, serviço de segredos do Linux). */
  vaultName: z.string(),
  /** Sem cofre, o que falta e o que fazer neste sistema. Nulo se o cofre está disponível. */
  vaultHint: z.string().nullable(),
  connectors: z.array(connectorSchema)
});

const integrationErrorSchema = z.object({ code: z.string(), message: z.string(), at: z.string() });

export const connectionStatusSchema = z.enum(['connected', 'error', 'disconnected']);

/**
 * De onde vem a credencial: colada e guardada no cofre (`token`), o login de uma ferramenta de linha de comando, lido a cada uso
 * (`cli`), ou a autorização renovável do login com a conta do provedor, também no cofre (`oauth`).
 */
export const credentialSourceSchema = z.enum(['token', 'cli', 'oauth']);
export type CredentialSource = z.infer<typeof credentialSourceSchema>;

/** A credencial nunca faz parte da resposta. */
/**
 * O estado da conexão como o motor o explica (a mesma regra da pré-checagem): `ok` serve, `attention` falhou com um motivo,
 * `disconnected` está sem credencial. `label`, `message` e `fix` são texto do Spock, nunca do provedor.
 */
export const connectionHealthSchema = z.object({
  state: z.enum(['ok', 'attention', 'disconnected']),
  reason: z.string().nullable(),
  label: z.string(),
  message: z.string().nullable(),
  fix: z.string().nullable()
});

export const connectionSchema = z.object({
  id: z.string(),
  provider: z.string(),
  name: z.string(),
  account: z.string(),
  status: connectionStatusSchema,
  scopes: z.array(z.string()),
  settings: z.record(z.string(), z.string()),
  connectedAt: z.string(),
  checkedAt: z.string(),
  lastSyncAt: z.string().nullable(),
  lastError: integrationErrorSchema.nullable(),
  connectorVersion: z.string(),
  credentialSource: credentialSourceSchema,
  projects: z.number(),
  health: connectionHealthSchema
});

export const connectionListSchema = z.object({ connections: z.array(connectionSchema) });
export const connectionResultSchema = z.object({ connection: connectionSchema });
export const removedSchema = z.object({ removed: z.boolean() });

export const syncExecutionSchema = z.object({
  id: z.string(),
  startedAt: z.string(),
  finishedAt: z.string().nullable(),
  status: z.enum(['running', 'succeeded', 'partial', 'failed']),
  incremental: z.boolean(),
  pages: z.number(),
  fetched: z.number(),
  created: z.number(),
  updated: z.number(),
  unchanged: z.number(),
  error: integrationErrorSchema.nullable()
});

export const projectIntegrationSchema = z.object({
  id: z.string(),
  projectId: z.string(),
  connectionId: z.string(),
  provider: z.string(),
  scope: z.object({ resource: z.string(), resourceName: z.string(), dataKinds: z.array(z.string()) }),
  policy: z.object({
    feedsKnowledge: z.boolean(),
    ide: ideLevelSchema,
    /** Ao iniciar a análise de uma tarefa, o Spock comenta no card e o move para "em andamento". Ausente (motor antigo) vale desligado. */
    trackProgress: z.boolean().optional()
  }),
  linkedAt: z.string(),
  connectionName: z.string(),
  connectionStatus: connectionStatusSchema,
  checkpoint: z.string().nullable(),
  syncing: z.boolean(),
  lastSync: syncExecutionSchema.nullable(),
  items: z.object({
    total: z.number(),
    byKind: z.record(z.string(), z.number()),
    byStatusCategory: z.record(z.string(), z.number()),
    lastSyncedAt: z.string().nullable()
  })
});

/** `projectName` é nulo quando o projeto não está autorizado neste computador. */
export const reachProjectSchema = z.object({
  projectId: z.string(),
  projectName: z.string().nullable(),
  resource: z.string(),
  resourceName: z.string(),
  dataKinds: z.array(z.object({ id: z.string(), label: z.string() })),
  feedsKnowledge: z.boolean(),
  ide: ideLevelSchema,
  linkedAt: z.string()
});

export const connectionReachSchema = z.object({
  connectionId: z.string(),
  impact: z.string(),
  projects: z.array(reachProjectSchema)
});

export const connectionReachListSchema = z.object({ connections: z.array(connectionReachSchema) });

export const integrationListSchema = z.object({ integrations: z.array(projectIntegrationSchema) });
export const integrationResultSchema = z.object({ integration: projectIntegrationSchema });
/** Só estado e contagens, nunca itens, títulos ou credenciais. O `runId` do aviso é o id da sincronização. */
export const syncEventDataSchema = z.object({
  projectId: z.string(),
  integrationId: z.string(),
  status: z.string(),
  incremental: z.boolean(),
  pages: z.number(),
  fetched: z.number(),
  created: z.number(),
  updated: z.number(),
  unchanged: z.number(),
  error: z.string().nullable()
});

export const SYNC_EVENT_TYPES = ['sync.started', 'sync.progress', 'sync.finished'] as const;

export type SyncEvent = {
  type: (typeof SYNC_EVENT_TYPES)[number];
  syncId: string;
  data: z.infer<typeof syncEventDataSchema>;
};

/** O endereço que a pessoa abre no navegador. O motor só espera o retorno: o término chega como `connection.oauth.completed`. */
export const oauthLoginSchema = z.object({
  login: z.object({ loginId: z.string(), authorizationUrl: z.string(), expiresAt: z.string() })
});
export const oauthCancelSchema = z.object({ cancelled: z.boolean() });

export const OAUTH_COMPLETED_EVENT = 'connection.oauth.completed';

/** Só estado e código: nenhum endereço, código de autorização ou token. O `runId` do aviso é o `loginId`. */
export const oauthCompletedDataSchema = z.object({
  loginId: z.string(),
  status: z.enum(['connected', 'cancelled', 'failed']),
  connectionId: z.string().nullable(),
  error: z.string().nullable(),
  message: z.string().nullable()
});

export type OAuthLogin = z.infer<typeof oauthLoginSchema>['login'];
export type OAuthCompleted = z.infer<typeof oauthCompletedDataSchema>;

export const syncResultSchema = z.object({ sync: syncExecutionSchema });
export const syncHistorySchema = z.object({ syncs: z.array(syncExecutionSchema) });

export type ConnectionReach = z.infer<typeof connectionReachSchema>;
export type Connector = z.infer<typeof connectorSchema>;
export type IntegrationCatalog = z.infer<typeof integrationCatalogSchema>;
export type ConnectionHealth = z.infer<typeof connectionHealthSchema>;
export type Connection = z.infer<typeof connectionSchema>;
export type ConnectionStatus = z.infer<typeof connectionStatusSchema>;
export type ProjectIntegration = z.infer<typeof projectIntegrationSchema>;
export type SyncExecution = z.infer<typeof syncExecutionSchema>;
