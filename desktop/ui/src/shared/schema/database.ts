import { z } from 'zod';

/** O que a pessoa informou neste computador. A senha nunca faz parte da resposta do motor. */
const databaseLocalSchema = z.object({
  host: z.string(),
  port: z.number().nullable(),
  database: z.string(),
  user: z.string(),
  savedAt: z.string()
});

export const databaseViewSchema = z.object({
  id: z.string(),
  engine: z.string(),
  ssl: z.boolean(),
  path: z.string().nullable(),
  maxRows: z.number().nullable(),
  /** O banco está no spock.yaml (o que a equipe versiona). Falso: foi configurado aqui e falta o plano que o declara. */
  declared: z.boolean(),
  local: databaseLocalSchema.nullable(),
  /** A senha está no cofre do sistema; o valor não sai do motor. */
  passwordStored: z.boolean(),
  /** Tem tudo o que precisa para a IDE conectar neste computador. No SQLite: declarado e com o arquivo no lugar. */
  configured: z.boolean(),
  /** Há um registro deste banco na pasta de dados deste computador (o que a tela edita e remove). */
  savedHere: z.boolean(),
  /** Só no SQLite: o arquivo do banco existe na pasta do projeto. Nulo nos bancos de rede. */
  fileExists: z.boolean().nullable()
});

/** O Node que o DBHub exige. O motor só o lê quando há bancos, e o mesmo texto vai ao stderr do `spock db`. */
export const nodeRuntimeSchema = z.object({
  state: z.enum(['ok', 'missing', 'tooOld', 'unreadable']),
  version: z.string().nullable(),
  required: z.string(),
  /** Frase pronta: "Node 24.1.0, ok", "Node ausente: ..." ou "Node 20.x: o DBHub exige 22.5.0 ou mais novo". */
  message: z.string()
});

/** Como um arquivo do projeto que liga o banco à IDE está em relação ao que o Spock geraria da declaração. */
export const ideLinkStateSchema = z.enum(['absent', 'inSync', 'differs', 'unreadable']);

/** O que o plano do Harness gravou para a IDE alcançar os bancos declarados. O conteúdo dos arquivos nunca vem. */
export const databaseIdeSchema = z.object({
  /** O arquivo do DBHub que o projeto versiona. */
  configPath: z.string(),
  config: ideLinkStateSchema,
  /** A chave `spock-db` nas IDEs do projeto, ou onde ela já foi gravada. */
  entries: z.array(z.object({ environment: z.string(), path: z.string(), state: ideLinkStateSchema }))
});

export const databaseOverviewSchema = z.object({
  projectId: z.string(),
  stableId: z.string().nullable(),
  vaultAvailable: z.boolean(),
  vaultName: z.string(),
  vaultHint: z.string().nullable(),
  databases: z.array(databaseViewSchema),
  /** Só na leitura da tela e só com bancos declarados ou salvos; ausente nas demais respostas. */
  node: nodeRuntimeSchema.nullish(),
  /** Só na leitura da tela e só com bancos declarados no projeto; ausente nas demais respostas. */
  ide: databaseIdeSchema.nullish()
});

export const databaseListSchema = z.object({ overview: databaseOverviewSchema });

export const databaseSavedSchema = z.object({
  overview: databaseOverviewSchema,
  /** O spock.yaml já tem este banco como foi informado; se não, falta o plano que o grava. */
  declarationInSync: z.boolean(),
  /** O que foi salvo mas merece atenção, como o arquivo do SQLite que ainda não existe. */
  warnings: z.array(z.string())
});

export const databaseCheckSchema = z.object({
  check: z.object({ id: z.string(), reachable: z.boolean(), message: z.string() })
});

const databaseQueryResultSchema = z.object({
  columns: z.array(z.string()),
  rows: z.array(z.array(z.union([z.string(), z.number(), z.boolean(), z.null()]))),
  rowCount: z.number(),
  truncated: z.boolean()
});

const databaseSchemaColumnSchema = z.object({
  name: z.string(),
  type: z.string(),
  nullable: z.boolean(),
  primaryKey: z.boolean()
});

const databaseSchemaResultSchema = z.object({
  tables: z.array(
    z.object({
      name: z.string(),
      columns: z.array(databaseSchemaColumnSchema),
      /** Segundo a estatística do banco; nulo quando ele não informa. */
      rowEstimate: z
        .number()
        .nullish()
        .transform((value) => value ?? null),
      sizeBytes: z
        .number()
        .nullish()
        .transform((value) => value ?? null)
    })
  ),
  indexes: z
    .array(
      z.object({
        table: z.string(),
        name: z.string(),
        columns: z.array(z.string()),
        unique: z.boolean(),
        primary: z.boolean()
      })
    )
    .default([]),
  relations: z.array(
    z.object({
      fromTable: z.string(),
      fromColumn: z.string(),
      toTable: z.string(),
      toColumn: z.string()
    })
  )
});

export const databaseQueryResponseSchema = z.object({ query: databaseQueryResultSchema });
export const databaseSchemaResponseSchema = z.object({ schema: databaseSchemaResultSchema });

export type NodeRuntime = z.infer<typeof nodeRuntimeSchema>;
export type IdeLinkState = z.infer<typeof ideLinkStateSchema>;
export type DatabaseIde = z.infer<typeof databaseIdeSchema>;
export type DatabaseView = z.infer<typeof databaseViewSchema>;
export type DatabaseOverview = z.infer<typeof databaseOverviewSchema>;
export type DatabaseSaved = z.infer<typeof databaseSavedSchema>;
export type DatabaseCheck = z.infer<typeof databaseCheckSchema>['check'];
export type DatabaseQueryResult = z.infer<typeof databaseQueryResultSchema>;
export type DatabaseSchemaResult = z.infer<typeof databaseSchemaResultSchema>;
export type DatabaseSchemaTable = DatabaseSchemaResult['tables'][number];
export type DatabaseSchemaIndex = DatabaseSchemaResult['indexes'][number];
