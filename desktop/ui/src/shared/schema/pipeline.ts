import { z } from 'zod';
import { itemImpactSchema } from './planning';

/**
 * A tarefa do ciclo tarefa → pull request (métodos `pipeline.task.*` do motor): a entidade com `taskId` estável, o contrato dos 16 passos que
 * ela carrega, os artefatos registrados (tipo, hash e referência, nunca o conteúdo) e a trilha das transições. `basis: observed` quer dizer
 * que o motor leu o registro e calculou o hash; `declared`, que quem chamou afirmou.
 */

export const stepStateSchema = z.enum(['pending', 'running', 'done', 'blocked', 'failed', 'skipped']);
export const stepOwnerSchema = z.enum(['engine', 'agent', 'person']);
export const applicabilitySchema = z.enum(['required', 'optional', 'dismissed']);
export const pipelineActorSchema = z.enum(['engine', 'agent', 'person']);
export const taskStatusSchema = z.enum(['open', 'blocked', 'done']);

export const pipelineClassificationSchema = z.object({
  kind: z.string(),
  risk: z.enum(['low', 'medium', 'high']),
  basis: z.enum(['declared', 'derived', 'default'])
});

export const pipelineStepSchema = z.object({
  id: z.string(),
  order: z.number(),
  name: z.string(),
  owner: stepOwnerSchema,
  inputs: z.array(z.string()),
  output: z.string(),
  criterion: z.string(),
  applicability: applicabilitySchema,
  applicabilityReason: z.string(),
  state: stepStateSchema,
  stateReason: z.string().nullable(),
  stateBasis: z.enum(['policy', 'declared']).nullable(),
  startedAt: z.string().nullable(),
  finishedAt: z.string().nullable(),
  updatedAt: z.string()
});

export const pipelineArtifactSchema = z.object({
  id: z.string(),
  stepId: z.string(),
  kind: z.string(),
  hash: z.string(),
  ref: z.string(),
  basis: z.enum(['observed', 'declared']),
  source: z.string(),
  facts: z.record(z.string(), z.string()),
  /** Só nos artefatos lidos do mapa do índice (impacto e plano técnico): os testes a rodar e os pontos cegos, não só contagens. */
  impact: itemImpactSchema.optional(),
  registeredAt: z.string(),
  registeredBy: pipelineActorSchema,
  superseded: z.boolean()
});

export const pipelineTransitionSchema = z.object({
  at: z.string(),
  actor: pipelineActorSchema,
  kind: z.enum(['create', 'step', 'artifact', 'classification', 'binding']),
  stepId: z.string().nullable(),
  from: z.string().nullable(),
  to: z.string().nullable(),
  reason: z.string()
});

export const pipelineTaskSchema = z.object({
  contract: z.literal('pipeline.task.v1'),
  catalogVersion: z.literal('pipeline.steps.v1'),
  taskId: z.string(),
  projectId: z.string(),
  key: z.string(),
  keys: z.array(z.string()),
  classification: pipelineClassificationSchema,
  plan: z.object({ planId: z.string(), version: z.number(), contentHash: z.string(), status: z.string() }).nullable(),
  branch: z.string().nullable(),
  worktreePath: z.string().nullable(),
  pullRequest: z.object({ number: z.number(), url: z.string().nullable() }).nullable(),
  createdAt: z.string(),
  updatedAt: z.string(),
  steps: z.array(pipelineStepSchema),
  artifacts: z.array(pipelineArtifactSchema),
  history: z.array(pipelineTransitionSchema),
  status: taskStatusSchema,
  currentStep: z.string().nullable()
});

/** O que falta para o passo andar: a mesma lista que a recusa do motor cita. */
export const pipelineGapSchema = z.object({
  kind: z.enum(['order', 'input', 'output', 'criterion', 'owner', 'state']),
  ref: z.string(),
  detail: z.string()
});

export const pipelineReadinessSchema = z.object({
  stepId: z.string(),
  canStart: z.boolean(),
  canComplete: z.boolean(),
  missing: z.array(pipelineGapSchema),
  /** Quem alimenta o passo (`spock_observes`, `agent_declares`, `person_decides` ou `no_producer`). Ausente em motor que ainda não informa o produtor do passo: a tela então não afirma nada. */
  feed: z.string().optional()
});

export const pipelineTaskResultSchema = z.object({
  task: pipelineTaskSchema,
  readiness: z.array(pipelineReadinessSchema)
});

export const pipelineOutcomeResultSchema = pipelineTaskResultSchema.extend({ created: z.boolean() });

export const pipelineTaskSummarySchema = z.object({
  taskId: z.string(),
  key: z.string(),
  kind: z.string(),
  risk: z.string(),
  status: taskStatusSchema,
  currentStep: z.string().nullable(),
  branch: z.string().nullable(),
  pullRequest: z.object({ number: z.number(), url: z.string().nullable() }).nullable(),
  requiredDone: z.number(),
  requiredTotal: z.number(),
  updatedAt: z.string()
});

export const pipelineListResultSchema = z.object({ tasks: z.array(pipelineTaskSummarySchema) });

/** `pipeline.task.sync`: o que cada adaptador leu agora. `pending` quer dizer que ainda não há o que o Spock observar; o passo fica como está. */
export const pipelineSyncItemSchema = z.object({
  source: z.string(),
  stepId: z.string(),
  result: z.enum(['registered', 'unchanged', 'pending', 'failed']),
  advanced: z.boolean(),
  code: z.string().nullable(),
  detail: z.string().nullable()
});

export const pipelineSyncResultSchema = pipelineTaskResultSchema.extend({ items: z.array(pipelineSyncItemSchema) });

/** `pipeline.task.open`: nunca vira erro. Sem `taskId`, o `warning` diz por que a tarefa do ciclo não foi aberta e o pedido segue sem ela. */
export const pipelineOpeningSchema = z.object({
  taskId: z.string().nullable(),
  key: z.string().nullable(),
  created: z.boolean(),
  status: taskStatusSchema.nullable(),
  warning: z.string().nullable(),
  /** O que o Spock escreveu no card do provedor ao abrir a tarefa; ausente quando a atualização do card está desligada. */
  tracker: z
    .object({
      state: z.enum(['done', 'partial', 'failed']),
      commented: z.boolean(),
      status: z.string().nullable(),
      reason: z.string().nullable()
    })
    .nullish()
});

export const pipelineHandoffResultSchema = z.object({
  registered: z.boolean(),
  changed: z.boolean(),
  artifactId: z.string().nullable(),
  reason: z.string().nullable(),
  pullRequest: z.number().nullable()
});

export type PipelineSyncItem = z.infer<typeof pipelineSyncItemSchema>;
export type PipelineSyncResult = z.infer<typeof pipelineSyncResultSchema>;
export type PipelineTaskSummary = z.infer<typeof pipelineTaskSummarySchema>;
export type PipelineTask = z.infer<typeof pipelineTaskSchema>;
export type PipelineStep = z.infer<typeof pipelineStepSchema>;
export type PipelineArtifact = z.infer<typeof pipelineArtifactSchema>;
export type PipelineReadiness = z.infer<typeof pipelineReadinessSchema>;
