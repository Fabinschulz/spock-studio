import { z } from 'zod';

/**
 * Registro de conhecimento aprovado (`knowledge.registry.*`) e biblioteca compartilhada (`knowledge.shared.*`).
 * Só estas telas chamam os métodos: a IDE propõe candidato por outro caminho e nunca aprova.
 */

export const KNOWLEDGE_KINDS = ['pattern', 'known-problem', 'business-rule', 'convention'] as const;
export const KNOWLEDGE_STATES = ['candidate', 'valid', 'superseded', 'invalidated'] as const;

/** Tudo é string no motor: um tipo, estado ou atualidade que a tela ainda não conhece aparece como veio. */
export const knowledgeAnchorSchema = z.object({ path: z.string(), hash: z.string().nullable() });

export const knowledgeOriginSchema = z.object({
  source: z.string(),
  runId: z.string().nullable(),
  model: z.string().nullable()
});

export const knowledgeEntrySchema = z.object({
  id: z.string(),
  projectId: z.string(),
  kind: z.string(),
  title: z.string(),
  text: z.string(),
  state: z.string(),
  classification: z.string(),
  anchors: z.array(knowledgeAnchorSchema),
  supersedes: z.string().nullable(),
  supersededBy: z.string().nullable(),
  conflictsWith: z.array(z.string()),
  origin: knowledgeOriginSchema,
  createdAt: z.string(),
  updatedAt: z.string(),
  decidedAt: z.string().nullable(),
  decisionNote: z.string().nullable(),
  shareable: z.boolean()
});

/** `freshness`: fresh, stale (arquivo ancorado mudou) ou anchor_missing (sumiu). Aviso, nunca exclusão. */
export const knowledgeViewSchema = knowledgeEntrySchema.extend({ freshness: z.string() });

export const knowledgeRegistryListSchema = z.object({ entries: z.array(knowledgeViewSchema) });
export const knowledgeRegistryEntrySchema = z.object({ entry: knowledgeEntrySchema });

export const sharedEntrySchema = z.object({
  id: z.string(),
  kind: z.string(),
  title: z.string(),
  whatIs: z.string(),
  problem: z.string(),
  whenToUse: z.string(),
  whenToAvoid: z.string(),
  technologies: z.array(z.string()),
  state: z.string(),
  sourceProjectId: z.string(),
  sourceEntryId: z.string(),
  promotedAt: z.string(),
  demotedAt: z.string().nullable(),
  note: z.string().nullable()
});

/** O nome do projeto de origem e o estado do registro dele só vão à tela da pessoa, nunca ao contexto de um modelo. */
export const sharedViewSchema = sharedEntrySchema.extend({
  sourceProject: z.string(),
  sourceState: z.string().nullable()
});

export const sharedListSchema = z.object({ entries: z.array(sharedViewSchema) });
export const sharedEntryResultSchema = z.object({ entry: sharedEntrySchema });

/** `code`: empty, secret, project-name, item-key, anchor, code-block ou stack. `match` nunca é um segredo. */
export const sharedFindingSchema = z.object({
  code: z.string(),
  field: z.string(),
  message: z.string(),
  match: z.string().nullable()
});

export const sharedCheckSchema = z.object({ findings: z.array(sharedFindingSchema) });

export const sharedConsumptionSchema = z.object({
  consumption: z.object({ enabled: z.boolean(), stacks: z.array(z.string()), available: z.number() })
});

/**
 * Conhecimento no repositório (`.spock/knowledge/`, DD-PB-5). O plano traz o arquivo exato e o hash a que a gravação fica
 * ligada; `placement`: absent, current ou conflict. `code` dos achados: item-key, secret ou size.
 */
export const repositoryFindingSchema = z.object({
  code: z.string(),
  message: z.string(),
  match: z.string().nullable()
});

export const repositoryPlanSchema = z.object({
  plan: z.object({
    entryId: z.string(),
    path: z.string(),
    content: z.string(),
    sha256: z.string(),
    placement: z.string(),
    findings: z.array(repositoryFindingSchema)
  })
});

export const repositoryUnpublishSchema = z.object({ path: z.string() });

/** `state`: published, changed (editado), outdated (o registro já não vale), new, imported ou invalid. */
export const repositoryFileSchema = z.object({
  path: z.string(),
  state: z.string(),
  entryId: z.string().nullable(),
  kind: z.string().nullable(),
  title: z.string().nullable(),
  reason: z.string().nullable()
});

export const repositoryStatusSchema = z.object({
  repository: z.object({ folder: z.string(), files: z.array(repositoryFileSchema) })
});

export const repositoryImportSchema = z.object({
  found: z.number(),
  proposed: z.array(knowledgeEntrySchema),
  skipped: z.array(z.object({ path: z.string(), reason: z.string() }))
});

export type KnowledgeView = z.infer<typeof knowledgeViewSchema>;
export type RepositoryPlan = z.infer<typeof repositoryPlanSchema>['plan'];
export type RepositoryFile = z.infer<typeof repositoryStatusSchema>['repository']['files'][number];
export type RepositoryStatus = z.infer<typeof repositoryStatusSchema>['repository'];
export type RepositoryImport = z.infer<typeof repositoryImportSchema>;
export type KnowledgeEntry = z.infer<typeof knowledgeEntrySchema>;
export type SharedView = z.infer<typeof sharedViewSchema>;
export type SharedEntry = z.infer<typeof sharedEntrySchema>;
export type SharedFinding = z.infer<typeof sharedFindingSchema>;
export type SharedConsumption = z.infer<typeof sharedConsumptionSchema>['consumption'];
