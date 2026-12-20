import { z } from 'zod';

/** O estado da tarefa antes de implementar: `blocked` tem pergunta bloqueante aberta; `not_assessed` é dado ausente, e dado ausente nunca libera. */
export const taskReadinessStateSchema = z.enum(['blocked', 'implementable', 'no_impact', 'not_assessed']);

export const readinessOwnerSchema = z.enum(['analyst', 'customer', 'documentation', 'system_owner']);

/** De onde a pessoa tirou a resposta: os mesmos papéis da pergunta, mais `other`. */
export const readinessSourceSchema = z.enum(['analyst', 'customer', 'documentation', 'system_owner', 'other']);

export const readinessQuestionStatusSchema = z.enum(['open', 'answered', 'dismissed', 'resolved']);

export const readinessAnswerSchema = z.object({
  at: z.string(),
  actor: z.string(),
  kind: z.enum(['answer', 'dismiss']),
  source: z.string(),
  who: z.string().nullable(),
  text: z.string(),
  reference: z.string().nullable(),
  valid: z.boolean(),
  sufficient: z.boolean(),
  note: z.string().nullable()
});

export const readinessQuestionSchema = z.object({
  id: z.string(),
  rule: z.string(),
  origin: z.enum(['rule', 'model']),
  blocking: z.boolean(),
  text: z.string(),
  why: z.string(),
  owners: z.array(z.string()),
  evidence: z.object({ source: z.string(), excerpt: z.string() }).nullable(),
  status: readinessQuestionStatusSchema,
  parentId: z.string().nullable(),
  openedInRound: z.number(),
  closedInRound: z.number().nullable(),
  closedBy: z.string().nullable(),
  answers: z.array(readinessAnswerSchema)
});

export const readinessImpactSchema = z.object({
  hasImpact: z.boolean(),
  kind: z.string(),
  risk: z.string(),
  signals: z.array(z.string()),
  dependents: z.number().nullable(),
  tests: z.number().nullable(),
  evidenceFiles: z.number().nullable(),
  basis: z.string(),
  notes: z.array(z.string())
});

export const readinessRoundSchema = z.object({
  contract: z.string(),
  projectId: z.string(),
  taskKey: z.string(),
  round: z.number(),
  parent: z.number().nullable(),
  at: z.string(),
  trigger: z.string(),
  actor: z.string(),
  inputHash: z.string(),
  ruleSet: z.string(),
  state: taskReadinessStateSchema,
  impact: readinessImpactSchema,
  questions: z.array(readinessQuestionSchema),
  opened: z.array(z.string()),
  closed: z.array(z.string()),
  model: z.object({
    state: z.enum(['not_requested', 'unavailable', 'used', 'failed']),
    code: z.string().nullable(),
    added: z.number()
  }),
  hash: z.string()
});

export const readinessRoundSummarySchema = z.object({
  round: z.number(),
  at: z.string(),
  trigger: z.string(),
  actor: z.string(),
  state: taskReadinessStateSchema,
  opened: z.array(z.string()),
  closed: z.array(z.string()),
  blockingOpen: z.number()
});

/** Onde a rodada foi gravada na spec da tarefa: `pending` é "o ambiente ainda não existe", e o histórico fica na máquina e no ticket até lá. */
export const readinessSpecStateSchema = z.object({
  state: z.enum(['pending', 'recorded', 'uncommitted', 'refused', 'failed']),
  path: z.string().nullable(),
  rounds: z.number(),
  commit: z.string().nullable(),
  reason: z.string().nullable(),
  at: z.string().nullable()
});

/** `sending` é um envio que não terminou com resposta: o comentário pode ter chegado, e a tela manda conferir o ticket antes de tentar de novo. */
export const readinessTicketStateSchema = z.object({
  state: z.enum(['none', 'sending', 'registered', 'failed']),
  round: z.number().nullable(),
  reason: z.string().nullable(),
  at: z.string().nullable(),
  available: z.boolean(),
  unavailable: z.string().nullable()
});

export const readinessRecordViewSchema = z.object({
  spec: readinessSpecStateSchema,
  ticket: readinessTicketStateSchema
});

/** O texto exato que iria ao ticket. O `hash` é o que a confirmação cita: mudou o texto, a confirmação não vale. */
export const readinessTicketPreviewSchema = z.object({
  projectId: z.string(),
  taskKey: z.string(),
  round: z.number(),
  text: z.string(),
  hash: z.string(),
  site: z.string().nullable(),
  alreadyRegistered: z.boolean(),
  state: readinessTicketStateSchema
});

export const taskReadinessViewSchema = z.object({
  projectId: z.string(),
  taskKey: z.string(),
  title: z.string().nullable(),
  summary: z.string().nullable(),
  state: taskReadinessStateSchema,
  reason: z.object({ code: z.string(), message: z.string() }).nullable(),
  blockingOpen: z.number(),
  optionalOpen: z.number(),
  round: readinessRoundSchema.nullable(),
  history: z.array(readinessRoundSummarySchema),
  modelConfigured: z.boolean(),
  record: readinessRecordViewSchema
});

export type TaskReadinessState = z.infer<typeof taskReadinessStateSchema>;
export type ReadinessOwner = z.infer<typeof readinessOwnerSchema>;
export type ReadinessSource = z.infer<typeof readinessSourceSchema>;
export type ReadinessAnswer = z.infer<typeof readinessAnswerSchema>;
export type ReadinessQuestion = z.infer<typeof readinessQuestionSchema>;
export type ReadinessImpact = z.infer<typeof readinessImpactSchema>;
export type ReadinessRound = z.infer<typeof readinessRoundSchema>;
export type ReadinessRoundSummary = z.infer<typeof readinessRoundSummarySchema>;
export type TaskReadinessView = z.infer<typeof taskReadinessViewSchema>;
export type ReadinessSpecState = z.infer<typeof readinessSpecStateSchema>;
export type ReadinessTicketState = z.infer<typeof readinessTicketStateSchema>;
export type ReadinessTicketPreview = z.infer<typeof readinessTicketPreviewSchema>;
