import { z } from 'zod';

import { contextDeliverySelectionEntrySchema } from './context-deliveries';

/**
 * O Boot: interpreta o pedido, confere o que a capacidade precisa, monta o plano e executa só leitura e preparação; o resto
 * abre a tela que já existe. O registro é do motor; a interface só mostra.
 */
/** O parecer de um juiz da revisão: o nome que o motor deu e o veredito, sem o motivo. */
export const bootJudgeVerdictSchema = z.object({
  id: z.string(),
  name: z.string(),
  verdict: z.enum(['approved', 'approved_with_warnings', 'rejected', 'inconclusive', 'not_run'])
});

export const bootStepSchema = z.object({
  id: z.string(),
  kind: z.enum(['check', 'context', 'index', 'capability', 'handoff']),
  title: z.string(),
  capabilityId: z.string().nullable(),
  method: z.string().nullable(),
  dependsOn: z.array(z.string()),
  operation: z.string(),
  status: z.enum(['pending', 'running', 'completed', 'skipped', 'failed', 'blocked']),
  startedAt: z.string().nullable(),
  finishedAt: z.string().nullable(),
  summary: z.string(),
  /** O que o Spock tirou do pedido para a consulta (período, quantidade), sempre dentro da faixa que o motor aceita. */
  arguments: z.record(z.string(), z.number()),
  /** Os filtros de lista fechada que o Spock tirou do pedido (`assignee: ['me']`); ausente nos Boots anteriores. */
  filters: z.record(z.string(), z.array(z.string())).optional(),
  argumentNotes: z.array(z.string()),
  evidence: z.array(z.string()),
  /** O parecer de cada juiz, só em passo de revisão; ausente nos demais e nos Boots anteriores. */
  judges: z.array(bootJudgeVerdictSchema).optional(),
  errorCode: z.string().nullable()
});

export const bootStateSchema = z.enum([
  'created',
  'interpreting',
  'awaitingClarification',
  'preparing',
  'planned',
  'executing',
  'completed',
  'failed',
  'cancelled',
  'interrupted'
]);

export const bootOutcomeSchema = z.enum([
  'answered',
  'prepared',
  'handoff',
  'needsClarification',
  'needsInput',
  'unsupported',
  'failed'
]);

export const bootAlternativeSchema = z.object({ capabilityId: z.string(), name: z.string(), reason: z.string() });

export const bootModelObservabilitySchema = z.object({
  /** Estágio do reconhecimento; nulo no Project Boot sem intenção. */
  stage: z.enum(['skipped', 'unavailable', 'failed', 'used']).nullable(),
  /** Provedor padrão configurado no momento; nulo se desconhecido nesta sessão. */
  provider: z.string().nullable(),
  /** Id do modelo da chamada de reconhecimento; nulo = sem dado (nunca fabricado). */
  modelId: z.string().nullable()
});

export const bootAttachmentRefSchema = z.object({
  id: z.string(),
  name: z.string(),
  mediaType: z.string().nullable().optional(),
  byteLength: z.number().int().nonnegative().nullable().optional()
});

export const bootHarnessObservabilitySchema = z.object({
  state: z.enum(['unknown', 'absent', 'applied', 'drift']),
  modified: z.number().int().nonnegative().default(0),
  missing: z.number().int().nonnegative().default(0),
  summary: z.string().nullable().optional()
});

export const bootJudgesObservabilitySchema = z.object({
  /** Capacidade quality.review_* concluída neste Boot; nulo = sem dado. */
  capabilityId: z.string().nullable(),
  /** Resumo do motor da revisão; nulo = sem dado (nunca inventa veredito). */
  summary: z.string().nullable(),
  /** Evidências do passo sobre juízes; vazio sem revisão. */
  notes: z.array(z.string()),
  /** O veredito de cada juiz que a revisão consultou; ausente sem revisão e nos Boots anteriores. */
  verdicts: z.array(bootJudgeVerdictSchema).optional()
});

export const bootResultSchema = z.object({
  outcome: bootOutcomeSchema,
  headline: z.string(),
  done: z.array(z.string()),
  consulted: z.array(z.string()),
  changes: z.array(z.string()),
  validations: z.array(z.string()),
  problems: z.array(z.string()),
  pending: z.array(z.string()),
  nextStep: z.string().nullable(),
  route: z.string().nullable(),
  routeLabel: z.string().nullable(),
  alternatives: z.array(bootAlternativeSchema),
  /** Peças used/skipped/empty do passo de contexto; ausente nos Boots anteriores à telemetria. */
  selection: z.array(contextDeliverySelectionEntrySchema).default([]),
  /** Métodos/passos consultados; ausente nos Boots anteriores à observabilidade. */
  toolsConsulted: z.array(z.string()).optional(),
  /** Sinal honesto do modelo; ausente nos Boots anteriores à observabilidade. */
  model: bootModelObservabilitySchema.optional(),
  /** Juízes só se quality.review_* concluiu neste Boot; ausente nos Boots anteriores. */
  judges: bootJudgesObservabilitySchema.optional(),
  /** Anexos indicados no pedido (sem bytes); ausente nos Boots anteriores. */
  attachmentRefs: z.array(bootAttachmentRefSchema).optional(),
  /** Harness no momento do Boot; ausente nos Boots anteriores. */
  harness: bootHarnessObservabilitySchema.optional()
});

export const bootRecordSchema = z.object({
  id: z.string(),
  version: z.number(),
  mode: z.enum(['request', 'project', 'work', 'recovery', 'autonomous']),
  origin: z.string(),
  source: z.string().nullable(),
  projectId: z.string().nullable(),
  stableProjectId: z.string().nullable(),
  state: bootStateSchema,
  autonomy: z.string(),
  request: z.string().nullable(),
  requestAttachments: z.array(bootAttachmentRefSchema).default([]),
  /** Uma linha do pedido parecia um segredo e foi omitida antes de usar e de guardar o texto. */
  requestRedacted: z.boolean(),
  hint: z.string().nullable(),
  intent: z
    .object({
      resolution: z.enum(['resolved', 'needsClarification', 'noMatch', 'outOfScope']),
      capabilityId: z.string().nullable(),
      // 'text' (léxico), 'explicit' (escolha direta) ou 'model' (segundo estágio, conferido pelo motor contra o catálogo).
      source: z.string(),
      domain: z.string().nullable(),
      candidates: z.array(
        z.object({ capabilityId: z.string(), score: z.number(), confidence: z.number(), matched: z.array(z.string()) })
      ),
      question: z.string().nullable(),
      objective: z.string(),
      modelStage: z.enum(['skipped', 'unavailable', 'failed', 'used'])
    })
    .nullable(),
  // O gasto de modelo do reconhecimento da intenção; nulo quando o modelo não foi chamado.
  modelUsage: z
    .object({
      calls: z.number(),
      inputTokens: z.number(),
      outputTokens: z.number(),
      /** Id do modelo da chamada; nulo quando desconhecido ou em registros antigos. */
      model: z.string().nullable()
    })
    .nullable(),
  plan: z
    .object({
      objective: z.string(),
      domain: z.string().nullable(),
      capabilities: z.array(z.string()),
      operation: z.string(),
      requiredLevel: z.string(),
      approvals: z.array(z.string()),
      risks: z.array(z.string()),
      successCriteria: z.array(z.string()),
      expectedResult: z.string()
    })
    .nullable(),
  steps: z.array(bootStepSchema),
  checkpoints: z.array(
    z.object({ at: z.string(), state: z.string(), stepId: z.string().nullable(), note: z.string() })
  ),
  result: bootResultSchema.nullable(),
  contextVersion: z.string().nullable(),
  recoversBootId: z.string().nullable(),
  recoveredByBootId: z.string().nullable(),
  /** As execuções que nasceram do handoff deste Boot; ausente quando nenhuma. */
  runIds: z.array(z.string()).optional(),
  createdAt: z.string(),
  updatedAt: z.string(),
  finishedAt: z.string().nullable(),
  errorCode: z.string().nullable()
});

/** O brief da tarefa (ficha agent.task_brief): opcional; só em pedido de mudança/investigação. */
export const taskBriefSchema = z.object({
  capability: z.literal('agent.task_brief'),
  outcome: z.literal('prepared'),
  kind: z.enum(['bugfix', 'feature', 'refactor', 'investigation', 'security']),
  risk: z.enum(['low', 'medium', 'high']),
  signals: z.array(z.string()),
  context: z.object({
    tool: z.string(),
    intent: z.enum(['development', 'investigation']),
    focus: z.string().nullable(),
    evidence: z.array(
      z.object({
        path: z.string(),
        startLine: z.number().int(),
        heading: z.string().nullable()
      })
    )
  }),
  constraints: z.array(z.string()),
  plan: z.object({
    steps: z.array(
      z.object({
        id: z.string(),
        tool: z.string().nullable(),
        when: z.enum(['start', 'before_edit', 'before_done']),
        why: z.string(),
        args: z.record(z.string(), z.string())
      })
    ),
    required: z.array(z.string()),
    optional: z.array(z.string())
  }),
  approvals: z.array(z.string()),
  limitations: z.array(z.string())
});

export const bootResponseSchema = z.object({
  boot: bootRecordSchema,
  brief: taskBriefSchema.optional()
});

export const bootListSchema = z.object({
  boots: z.array(
    z.object({
      id: z.string(),
      mode: z.string(),
      state: bootStateSchema,
      projectId: z.string().nullable(),
      createdAt: z.string(),
      finishedAt: z.string().nullable(),
      recoversBootId: z.string().nullable(),
      recoveredByBootId: z.string().nullable(),
      outcome: bootOutcomeSchema.nullable(),
      headline: z.string().nullable(),
      /** Um Boot interrompido não tem manchete: o objetivo é o que o distingue na lista. */
      objective: z.string().nullable(),
      /** O motor só aceita retomar o interrompido que tem plano e ainda não foi recuperado. */
      resumable: z.boolean(),
      capabilities: z.array(z.string())
    })
  )
});

export const bootCapabilitySchema = z.object({
  id: z.string(),
  name: z.string(),
  description: z.string(),
  domain: z.string(),
  goals: z.array(z.string()),
  operation: z.string(),
  mode: z.enum(['direct', 'handoff', 'composite']),
  route: z.string().nullable(),
  agents: z.array(z.string()),
  skills: z.array(z.string()),
  workflows: z.array(z.string()),
  composes: z.array(z.string()),
  expectedResult: z.string(),
  preconditions: z.array(z.string()),
  parameters: z.array(z.object({ name: z.string(), label: z.string(), min: z.number(), max: z.number() })),
  needs: z.array(z.string()),
  availability: z.enum([
    'available',
    'partial',
    'unavailable',
    'notConfigured',
    'blockedByPermission',
    'dependsOnIntegration',
    'maintenance'
  ]),
  reason: z.string().nullable(),
  verdict: z.enum(['allowed', 'handoffOnly', 'denied']),
  needsApproval: z.boolean(),
  requiredLevel: z.number()
});

export const bootCapabilitiesSchema = z.object({ autonomy: z.number(), capabilities: z.array(bootCapabilitySchema) });

export type BootRecord = z.infer<typeof bootRecordSchema>;
export type BootStep = z.infer<typeof bootStepSchema>;
export type BootJudgeVerdict = z.infer<typeof bootJudgeVerdictSchema>;
export type BootResult = z.infer<typeof bootResultSchema>;
export type BootCapability = z.infer<typeof bootCapabilitySchema>;
export type TaskBrief = z.infer<typeof taskBriefSchema>;

const bootStepStatusSchema = z.enum(['pending', 'running', 'completed', 'skipped', 'failed', 'blocked']);

const bootProgressStepSchema = z.object({
  id: z.string(),
  title: z.string(),
  kind: z.string(),
  status: bootStepStatusSchema,
  summary: z.string()
});

/**
 * O andamento de um pedido enquanto ele roda, no canal de eventos do motor (o pedido só responde no fim). Só o que o motor
 * confirmou: uma transição gravada, o plano, um passo que começou ou terminou.
 */
export const bootProgressSchema = z.discriminatedUnion('type', [
  z.object({
    type: z.literal('boot.state'),
    data: z.object({ bootId: z.string(), state: bootStateSchema, stepId: z.string().nullable(), note: z.string() })
  }),
  z.object({
    type: z.literal('boot.plan'),
    data: z.object({ bootId: z.string(), steps: z.array(bootProgressStepSchema) })
  }),
  z.object({
    type: z.literal('boot.step'),
    data: bootProgressStepSchema.extend({ bootId: z.string() })
  })
]);

export type BootProgressEvent = z.infer<typeof bootProgressSchema>;
