import { z } from 'zod';

import { runStartedSchema, snapshotOf } from './run';

/** Stacks vêm do contexto do motor. */
export const workflowStartInputSchema = z.object({
  goal: z.string().min(1),
  impact: z.boolean().optional(),
  requiresApproval: z.boolean().optional(),
  /** O motor recusa se não houver modelo configurado. */
  useModel: z.boolean().optional(),
  /** O Boot de origem; só guardado no diário da execução, o runtime de IA não o recebe. */
  bootId: z.string().optional()
});

/** Parâmetros de workflow.start; espelha contracts/schemas/ai/workflow.start.params.schema.json */
export const workflowStartParamsSchema = z
  .object({
    projectId: z.string().min(1),
    input: workflowStartInputSchema.optional()
  })
  .strict();

export const workflowStartResultSchema = runStartedSchema;

export type WorkflowStartInput = z.infer<typeof workflowStartInputSchema>;

/**
 * Como o arquivo do projeto está agora em relação ao que o índice leu (o hash da evidência é o da indexação, não o da execução). O motor
 * calcula na leitura do retrato; um valor que esta versão não conhece vira `unknown`, nunca `current`.
 */
export const evidenceFreshnessSchema = z.enum(['current', 'changed', 'missing', 'unknown']);

export type EvidenceFreshness = z.infer<typeof evidenceFreshnessSchema>;

const evidenceSchema = z.object({
  filePath: z.string(),
  excerpt: z.string(),
  chunkId: z.string(),
  hash: z.string().optional(),
  score: z.number().optional(),
  freshness: evidenceFreshnessSchema.optional().catch('unknown')
});

const failureSchema = z.object({ code: z.string(), message: z.string() });

const impactSchema = z.object({
  schema: z.literal('engineering.impact.v1'),
  areas: z.array(z.string()),
  risks: z.array(z.string()),
  evidence: z.array(z.string())
});

const graphNeighborSchema = z.object({ file: z.string(), kind: z.enum(['imports', 'uses', 'tests']) });

/**
 * - `read`: o mapa leu o arquivo; as listas são as relações que ele registrava (podem ser nenhuma, e isso não prova ausência);
 * - `unmapped`: código de uma linguagem sem extrator, então o mapa não vê relação nenhuma dele;
 * - `noExtractor`: não é código que o mapa leia;
 * - `notIndexed`: o arquivo não estava mais no índice, e não se sabe das relações dele;
 * - `notRead`: o tempo acabou ou o índice falhou na leitura. Um estado que esta versão não conhece vale como `notRead`.
 */
const graphStateSchema = z.enum(['read', 'unmapped', 'noExtractor', 'notIndexed', 'notRead']).catch('notRead');

/** O que cada arquivo gravado tem em comum nas duas versões do grafo; só os dependentes mudam de forma. */
const graphFileCommon = {
  file: z.string(),
  state: graphStateSchema,
  indexedAt: z.string().nullable(),
  dependencies: z.object({ total: z.number(), items: z.array(graphNeighborSchema) })
};

/** As dependências dos arquivos que o impacto cita, como o mapa as registrava quando a execução rodou (engineering.impact.graph.v1). */
const dependencyGraphV1Schema = z.object({
  schema: z.literal('engineering.impact.graph.v1'),
  source: z.literal('index'),
  /** Falso quando o índice da execução tinha parte do projeto por indexar, inválida ou cortada. */
  indexComplete: z.boolean(),
  readAt: z.string(),
  files: z.array(
    z.object({
      ...graphFileCommon,
      /** `total` é a contagem verdadeira; `cut` diz que o índice cortou os dependentes antes disso. */
      dependents: z.object({ total: z.number(), cut: z.boolean(), items: z.array(graphNeighborSchema) })
    })
  )
});

/**
 * A faixa do caminho até um dependente (nunca uma probabilidade). Uma faixa que esta versão não conhece vale como `possible`, a mais fraca:
 * nunca sobe a certeza de um caminho.
 */
export const pathStrengthSchema = z.enum(['strong', 'probable', 'possible']).catch('possible');

export type PathStrength = z.infer<typeof pathStrengthSchema>;

/** Um dependente alcançado pela travessia: `distance` saltos do arquivo gravado, passando por `via` no último salto. */
const graphNodeSchema = z.object({
  file: z.string(),
  kind: z.enum(['imports', 'uses', 'tests']),
  distance: z.number(),
  strength: pathStrengthSchema,
  /** A menor classe de confiança do caminho, como o índice a guarda; um valor novo do motor chega como texto. */
  pathConfidence: z.string(),
  via: z.string()
});

/** O que o mapa não enxerga na leitura; `where` é um arquivo, uma linguagem ou nulo (vale para a leitura inteira). */
export const blindSpotSchema = z.object({ kind: z.string(), detail: z.string(), where: z.string().nullable() });

/**
 * O grafo com o transitivo (engineering.impact.graph.v2, do `ai.ack.v4`): cada dependente traz distância, força e classe do caminho, e o
 * grafo traz o corte, os pontos cegos (sempre pelo menos um) e o que mudou depois da indexação.
 */
const dependencyGraphV2Schema = z.object({
  schema: z.literal('engineering.impact.graph.v2'),
  source: z.literal('index'),
  indexComplete: z.boolean(),
  readAt: z.string(),
  /** Até quantos saltos a travessia foi. */
  depth: z.number(),
  graphRevision: z.number().nullable(),
  files: z.array(
    z.object({
      ...graphFileCommon,
      dependents: z.object({ total: z.number(), cut: z.boolean(), items: z.array(graphNodeSchema) })
    })
  ),
  cut: z.object({
    byDepth: z.array(z.object({ depth: z.number(), omitted: z.number() })),
    byTotal: z.number(),
    omitted: z.number()
  }),
  blindSpots: z.array(blindSpotSchema),
  stale: z.object({ checked: z.boolean(), files: z.array(z.string()) })
});

/** Execuções guardadas antes do `ai.ack.v4` têm o v1; as novas, o v2. As duas se leem. */
const dependencyGraphSchema = z.discriminatedUnion('schema', [dependencyGraphV1Schema, dependencyGraphV2Schema]);

export type DependencyGraph = z.infer<typeof dependencyGraphSchema>;
export type DependencyGraphV2 = z.infer<typeof dependencyGraphV2Schema>;

/** A opinião do juiz por modelo (EV-JUDGE-001) não é veredito. */
const judgmentSchema = z.object({
  criteriaVersion: z.string(),
  scores: z.record(z.string(), z.number()),
  rationale: z.string(),
  evidence: z.array(z.string()).default([]),
  model: z.string(),
  modelVersion: z.string()
});

const evaluationSchema = z.object({
  verdict: z.literal('deterministic'),
  judge: z.enum(['not_run', 'passed', 'failed']),
  tokens: z.number(),
  judgment: judgmentSchema.optional()
});

/** O resultado de workflow.start no run.snapshot. A fixture golden workflow-snapshot.json sai de uma execução real. */
export const workflowResultSchema = z.object({
  kind: z.literal('workflow'),
  // Uma execução que falhou não tem resumo: o resultado traz só `error`. Exigir o resumo fazia a página recusar o retrato inteiro.
  summary: z.string().default(''),
  error: failureSchema.optional(),
  evidence: z.array(evidenceSchema).default([]),
  limitations: z.array(z.object({ code: z.string(), message: z.string() })).default([]),
  impact: impactSchema.optional(),
  /** Só vem em execução feita depois de o motor gravar as dependências, e só com impacto. */
  dependencyGraph: dependencyGraphSchema.optional(),
  evaluation: evaluationSchema.optional(),
  actions: z
    .array(
      z.object({
        id: z.string(),
        kind: z.string(),
        summary: z.string(),
        target: z.string().optional(),
        status: z.string()
      })
    )
    .optional(),
  /** Só vem em execuções que usaram modelo. */
  usage: z.object({ modelCalls: z.number(), inputTokens: z.number(), outputTokens: z.number() }).optional()
});

export const workflowSnapshotSchema = snapshotOf(workflowResultSchema);

export type WorkflowSnapshot = z.infer<typeof workflowSnapshotSchema>;
