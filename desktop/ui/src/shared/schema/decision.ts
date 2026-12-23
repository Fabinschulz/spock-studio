import { z } from 'zod';

/** Uma decisão guarda os fatos que o motor tinha no instante do registro; não se edita nem se apaga. */

/** Uma execução ligada à decisão, como era quando a decisão foi registrada. */
export const decisionRunSchema = z.object({
  runId: z.string(),
  kind: z.string(),
  state: z.string(),
  startedAt: z.string()
});

export const decisionFactSchema = z.object({ id: z.string(), group: z.string(), text: z.string() });

/**
 * Uma versão candidata do destino. O suporte é o que o catálogo embutido dizia no dia do registro; fora do catálogo
 * (`line-unknown`, `technology-unknown`) os campos de suporte vêm nulos e a tela escreve "Sem dado".
 */
export const destinationVersionSchema = z.object({
  technologyId: z.string().nullable(),
  name: z.string(),
  cycle: z.string(),
  catalog: z.enum(['listed', 'line-unknown', 'technology-unknown']),
  channel: z.string().nullable(),
  status: z.string().nullable(),
  eol: z.string().nullable(),
  latest: z.string().nullable(),
  /** A linha que a política de versões recomendava para produção naquele dia. */
  recommended: z.string().nullable()
});

/** Os campos estruturados da decisão do destino da modernização (origem `destination`). */
export const decisionDestinationSchema = z.object({
  versions: z.array(destinationVersionSchema),
  catalogGeneratedAt: z.string(),
  constraints: z.object({
    database: z.string().nullable(),
    hosting: z.string().nullable(),
    pipeline: z.string().nullable()
  }),
  discarded: z.array(z.object({ option: z.string(), reason: z.string() })),
  project: z.object({ projectId: z.string(), name: z.string() }).nullable()
});

export const managementDecisionSchema = z.object({
  id: z.string(),
  projectId: z.string(),
  recordedAt: z.string(),
  title: z.string(),
  decision: z.string(),
  rationale: z.string().nullable(),
  runs: z.array(decisionRunSchema),
  facts: z.array(decisionFactSchema),
  /** O que ficou de fora do pacote de fatos de propósito. */
  withheld: z.array(z.string()),
  /** `manual`, `modernization` ou `destination`; ausente nos registros gravados antes de a origem existir. */
  origin: z.string().nullish(),
  /** Só na decisão do destino. */
  destination: decisionDestinationSchema.nullish(),
  /** A decisão que esta substituiu; a anterior continua gravada como estava. */
  supersedes: z.string().nullish()
});

/** Sem os fatos, só quantos são; eles vêm em `decision.get`. */
export const decisionSummarySchema = z.object({
  id: z.string(),
  recordedAt: z.string(),
  title: z.string(),
  decision: z.string(),
  rationale: z.string().nullable(),
  runs: z.array(decisionRunSchema),
  /** Nulo nos registros gravados antes de a origem existir: o motor não adivinha. */
  origin: z.string().nullable(),
  factCount: z.number(),
  destination: decisionDestinationSchema.nullish(),
  supersedes: z.string().nullish(),
  /** A decisão que substituiu esta: ela não vale mais. */
  supersededBy: z.string().nullish()
});

export const decisionListSchema = z.object({ decisions: z.array(decisionSummarySchema) });

/** `redacted` é verdadeiro quando algum trecho parecia um segredo e foi substituído antes de guardar. */
export const decisionRecordResultSchema = z.object({ decision: managementDecisionSchema, redacted: z.boolean() });

export const decisionGetSchema = z.object({ decision: managementDecisionSchema });

export const DECISION_LIMITS = { title: 120, decision: 1000, rationale: 2000, runs: 10 } as const;

const destinationEntrySchema = z.object({
  id: z.string(),
  recordedAt: z.string(),
  title: z.string(),
  decision: z.string(),
  rationale: z.string().nullable(),
  destination: decisionDestinationSchema,
  supersedes: z.string().nullable(),
  supersededBy: z.string().nullable()
});

const destinationStateSchema = z.object({
  /** A decisão do destino que vale; nula quando ninguém registrou. */
  current: destinationEntrySchema.nullable(),
  /** As substituídas, da mais recente para a mais antiga, até o teto do motor. */
  previous: z.array(destinationEntrySchema),
  previousTotal: z.number(),
  /** O que a pessoa pode escolher: as linhas do catálogo embutido e os outros projetos autorizados. */
  options: z.object({
    catalogGeneratedAt: z.string(),
    technologies: z.array(
      z.object({
        id: z.string(),
        name: z.string(),
        /** A linha que a política recomenda hoje para produção. */
        recommended: z.string().nullable(),
        lines: z.array(
          z.object({
            cycle: z.string(),
            channel: z.string(),
            status: z.string(),
            eol: z.string().nullable(),
            latest: z.string().nullable()
          })
        )
      })
    ),
    projects: z.array(z.object({ projectId: z.string(), name: z.string() }))
  })
});

/** Resposta de modernization.destination.get. */
export const modernizationDestinationSchema = z.object({ destination: destinationStateSchema });

/** Resposta de modernization.destination.record: o estado depois do registro, a decisão criada e se houve redação. */
export const modernizationDestinationRecordSchema = z.object({
  destination: destinationStateSchema,
  decisionId: z.string(),
  redacted: z.boolean()
});

export const DESTINATION_LIMITS = {
  versions: 8,
  technology: 60,
  version: 40,
  constraint: 300,
  discarded: 10,
  option: 120,
  reason: 500
} as const;

export type ManagementDecision = z.infer<typeof managementDecisionSchema>;
export type DecisionSummary = z.infer<typeof decisionSummarySchema>;
export type DecisionDestination = z.infer<typeof decisionDestinationSchema>;
export type DestinationVersion = z.infer<typeof destinationVersionSchema>;
export type DestinationEntry = z.infer<typeof destinationEntrySchema>;
export type ModernizationDestination = z.infer<typeof destinationStateSchema>;
export type DestinationOptions = ModernizationDestination['options'];
