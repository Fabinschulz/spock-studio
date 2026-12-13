import { z } from 'zod';

/**
 * A decisão da pessoa sobre a entrega (métodos `pipeline.decision.*`) e as lições de engenharia (métodos `learning.lesson.*`). Aprovar a avaliação do
 * Spock não aprova o pull request nem faz o merge: isso é do provedor Git, e `outsideSpock` diz isso na própria resposta.
 */

export const decisionKindSchema = z.enum(['approve_evaluation', 'request_changes', 'reject']);
export const decisionStateSchema = z.enum(['recorded', 'applied']);
export const causeKindSchema = z.enum(['context', 'planning', 'execution', 'validation', 'undetermined']);

export const divergenceRefSchema = z.object({ kind: z.string(), ref: z.string(), note: z.string() });

export const causeEvidenceSchema = z.object({ kind: z.string(), ref: z.string(), detail: z.string() });

export const divergenceSchema = z.object({
  id: z.string(),
  kind: z.string(),
  ref: z.string(),
  description: z.string(),
  cause: causeKindSchema,
  ruleId: z.string(),
  evidence: z.array(causeEvidenceSchema),
  startStep: z.string().nullable(),
  proposal: z.string()
});

export const affectedStepSchema = z.object({
  stepId: z.string(),
  name: z.string(),
  state: z.string(),
  reason: z.string()
});

export const criticalAnalysisSchema = z.object({
  method: z.string(),
  taskId: z.string(),
  iteration: z.number(),
  evaluationRef: z.string().nullable(),
  evaluationInputsHash: z.string().nullable(),
  gates: z.string(),
  planVersion: z.number().nullable(),
  planStatus: z.string().nullable(),
  divergences: z.array(divergenceSchema),
  causes: z.array(z.object({ cause: causeKindSchema, count: z.number() })),
  primaryCause: causeKindSchema,
  startSteps: z.array(z.string()),
  startBasis: z.enum(['cause', 'person', 'default', 'none']),
  reopen: z.array(affectedStepSchema),
  proposals: z.array(z.string()),
  limitations: z.array(z.string())
});

export const decisionRecordSchema = z.object({
  id: z.string(),
  key: z.string(),
  iteration: z.number(),
  kind: decisionKindSchema,
  state: decisionStateSchema,
  at: z.string(),
  actor: z.string(),
  reason: z.string(),
  problem: z.string().nullable(),
  expected: z.string().nullable(),
  guidance: z.string().nullable(),
  evidence: z.array(divergenceRefSchema),
  evaluationRef: z.string().nullable(),
  evaluationInputsHash: z.string().nullable(),
  gates: z.string().nullable(),
  planVersion: z.number().nullable(),
  analysis: criticalAnalysisSchema.nullable(),
  preserved: z.array(
    z.object({ artifactId: z.string(), stepId: z.string(), kind: z.string(), hash: z.string(), ref: z.string() })
  ),
  reopened: z.array(z.object({ stepId: z.string(), result: z.string(), note: z.string() })),
  scope: z
    .object({
      remove: z.array(z.string()),
      add: z.array(z.object({ key: z.string(), title: z.string() })),
      planId: z.string().nullable(),
      fromVersion: z.number().nullable(),
      newVersion: z.number().nullable()
    })
    .nullable(),
  maxIterations: z.number()
});

export const iterationViewSchema = z.object({
  taskId: z.string(),
  iteration: z.number(),
  maxIterations: z.number(),
  exhausted: z.boolean(),
  decisions: z.array(decisionRecordSchema),
  outsideSpock: z.array(z.string())
});

export const decisionOutcomeSchema = z.object({
  decision: decisionRecordSchema,
  iterations: iterationViewSchema,
  created: z.boolean()
});

export const analysisResultSchema = z.object({ analysis: criticalAnalysisSchema });
export const iterationsResultSchema = z.object({ iterations: iterationViewSchema });

export const lessonLayerIdSchema = z.enum([
  'task_memory',
  'project_memory',
  'engineering_lesson',
  'agent_learning',
  'configuration_change',
  'harness_policy'
]);
export const lessonStateSchema = z.enum(['proposed', 'evaluated', 'versioned', 'promoted', 'rejected']);

export const layerInfoSchema = z.object({
  id: lessonLayerIdSchema,
  scope: z.string(),
  evalRunner: z.string().nullable(),
  promotable: z.boolean(),
  affectsAllAgents: z.boolean(),
  promotionTarget: z.string(),
  description: z.string(),
  evalNotRequired: z.boolean()
});

export const evalEvidenceSchema = z.object({
  id: z.string(),
  phase: z.enum(['baseline', 'after']),
  at: z.string(),
  verdict: z.string(),
  method: z.string(),
  referenceId: z.string().nullable(),
  note: z.string()
});

export const lessonRecordSchema = z.object({
  contract: z.literal('learning.lesson.v1'),
  id: z.string(),
  projectId: z.string(),
  layer: lessonLayerIdSchema,
  state: lessonStateSchema,
  createdBy: z.string(),
  createdAt: z.string(),
  updatedAt: z.string(),
  origin: z.object({
    kind: z.string(),
    taskId: z.string().nullable(),
    decisionId: z.string().nullable(),
    iteration: z.number().nullable()
  }),
  content: z.object({ title: z.string(), problem: z.string(), improvement: z.string() }),
  contentHash: z.string(),
  impact: z.object({ note: z.string(), affectsAllAgents: z.boolean(), requiresHarnessApply: z.boolean() }).nullable(),
  evidences: z.array(evalEvidenceSchema),
  versions: z.array(
    z.object({ number: z.number(), contentHash: z.string(), evidenceId: z.string(), at: z.string(), by: z.string() })
  ),
  promotion: z
    .object({ at: z.string(), by: z.string(), note: z.string(), target: z.string(), targetRef: z.string().nullable() })
    .nullable(),
  rejectionNote: z.string().nullable(),
  history: z.array(
    z.object({ at: z.string(), actor: z.string(), from: z.string().nullable(), to: z.string(), note: z.string() })
  )
});

export const lessonViewSchema = z.object({
  lesson: lessonRecordSchema,
  info: layerInfoSchema,
  verdict: z.string().nullable(),
  eligible: z.boolean(),
  blocker: z.string().nullable()
});

export const lessonSummarySchema = z.object({
  id: z.string(),
  layer: lessonLayerIdSchema,
  state: lessonStateSchema,
  title: z.string(),
  taskId: z.string().nullable(),
  verdict: z.string().nullable(),
  version: z.number(),
  eligible: z.boolean(),
  updatedAt: z.string()
});

export const lessonResultSchema = z.object({ lesson: lessonViewSchema });
export const lessonOutcomeSchema = lessonResultSchema.extend({ created: z.boolean() });
export const lessonListResultSchema = z.object({
  lessons: z.array(lessonSummarySchema),
  layers: z.array(layerInfoSchema)
});

export type DecisionKind = z.infer<typeof decisionKindSchema>;
export type CauseKind = z.infer<typeof causeKindSchema>;
export type CriticalAnalysis = z.infer<typeof criticalAnalysisSchema>;
export type DecisionRecord = z.infer<typeof decisionRecordSchema>;
export type IterationView = z.infer<typeof iterationViewSchema>;
export type LessonView = z.infer<typeof lessonViewSchema>;
export type LessonSummary = z.infer<typeof lessonSummarySchema>;
export type LayerInfo = z.infer<typeof layerInfoSchema>;
