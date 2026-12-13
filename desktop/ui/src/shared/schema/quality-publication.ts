import { z } from 'zod';

/**
 * Publicação do resultado de uma avaliação no Jira (`quality.publication.*`). O que o motor fecha em vocabulário (estado,
 * tipo de item, modo de acesso) chega como texto: um valor que a tela ainda não conhece aparece como veio.
 */

/** Um pedaço do texto que o Jira recebe: título, parágrafo ou lista. A tela mostra exatamente isto, e não outra versão. */
export const publicationBlockSchema = z.object({
  /** `heading`, `paragraph` ou `list`. */
  kind: z.string(),
  text: z.string().nullable(),
  items: z.array(z.string()).nullable()
});

export const publicationTargetSchema = z.object({
  integrationId: z.string(),
  connectionName: z.string(),
  provider: z.string(),
  /** Só o endereço do site; nunca a credencial. */
  site: z.string(),
  projectKey: z.string(),
  projectName: z.string(),
  /** `classic`, `scoped` ou `oauth`. */
  accessMode: z.string(),
  writable: z.boolean(),
  reason: z.string().nullable(),
  requiredScopes: z.array(z.string())
});

export const publicationImageSchema = z.object({
  file: z.string(),
  fileName: z.string(),
  scenarioId: z.string(),
  stepIndex: z.number(),
  sha256: z.string(),
  bytes: z.number(),
  /** `pending`, `sent`, `failed` ou `not_sent`. */
  state: z.string(),
  code: z.string().nullable()
});

export const publicationResultSchema = z.object({
  key: z.string().nullable(),
  url: z.string().nullable(),
  code: z.string().nullable(),
  message: z.string().nullable(),
  at: z.string().nullable()
});

export const publicationItemSchema = z.object({
  /** `summary` ou `defect:<cenário>`. */
  id: z.string(),
  /** `comment` ou `issue`. */
  kind: z.string(),
  destination: z.string(),
  title: z.string(),
  issueType: z.string().nullable(),
  body: z.array(publicationBlockSchema),
  labels: z.array(z.string()),
  images: z.array(publicationImageSchema),
  redactions: z.number(),
  contentHash: z.string(),
  /** `pending`, `sent`, `failed`, `not_sent` ou `duplicate`. */
  state: z.string(),
  result: publicationResultSchema.nullable()
});

export const publicationOptionsSchema = z.object({
  integrationId: z.string(),
  taskKey: z.string().nullable(),
  summary: z.boolean(),
  defectScenarioIds: z.array(z.string()),
  issueType: z.string(),
  imageFiles: z.array(z.string())
});

export const publicationSchema = z.object({
  contract: z.string(),
  id: z.string(),
  projectId: z.string(),
  assessmentId: z.string(),
  runId: z.string(),
  planHash: z.string(),
  destination: z.object({
    integrationId: z.string(),
    provider: z.string(),
    site: z.string(),
    projectKey: z.string(),
    projectName: z.string(),
    taskKey: z.string().nullable()
  }),
  options: publicationOptionsSchema,
  /** `previewed`, `sending`, `published`, `partial`, `failed` ou `unknown`. */
  state: z.string(),
  previewHash: z.string(),
  createdAt: z.string(),
  confirmedAt: z.string().nullable(),
  finishedAt: z.string().nullable(),
  items: z.array(publicationItemSchema),
  warnings: z.array(z.string()),
  code: z.string().nullable(),
  message: z.string().nullable()
});

export const publicationTargetsResultSchema = z.object({ targets: z.array(publicationTargetSchema) });
export const publicationResultEnvelopeSchema = z.object({ publication: publicationSchema });
export const publicationListResultSchema = z.object({ publications: z.array(publicationSchema) });

export type PublicationBlock = z.infer<typeof publicationBlockSchema>;
export type PublicationTarget = z.infer<typeof publicationTargetSchema>;
export type PublicationImage = z.infer<typeof publicationImageSchema>;
export type PublicationItem = z.infer<typeof publicationItemSchema>;
export type Publication = z.infer<typeof publicationSchema>;
