import { z } from 'zod';

/** Espelha `RunCatalog` no motor e é conferido contra as fixtures de `contracts/fixtures/runs`. */

/** Na ordem em que a tela os oferece. */
export const RUN_KINDS = [
  'apply',
  'validate',
  'revert',
  'workflow',
  'agent',
  'security',
  'idea',
  'infrastructure',
  'assistant',
  'investigation',
  'routine',
  'assessment'
] as const;

/** Os estados de uma execução, os mesmos de `RunStates` no motor. */
export const RUN_STATES = [
  'awaiting_approval',
  'running',
  'validating',
  'completed',
  'completed_with_limitations',
  'failed',
  'requires_intervention',
  'cancelled'
] as const;

/** Esperam uma ação da pessoa: aprovar ou decidir. */
export const WAITING_RUN_STATES = ['awaiting_approval', 'requires_intervention'] as const;

/** Ainda não terminaram. */
export const ACTIVE_RUN_STATES = ['awaiting_approval', 'running', 'validating'] as const;

const has = (states: readonly string[], state: string): boolean => states.includes(state);

export const isWaitingRun = (state: string): boolean => has(WAITING_RUN_STATES, state);

export const isActiveRun = (state: string): boolean => has(ACTIVE_RUN_STATES, state);

/** Terminou e entregou, com ou sem ressalvas. */
export const isSucceededRun = (state: string): boolean =>
  state === 'completed' || state === 'completed_with_limitations';

export type RunKind = (typeof RUN_KINDS)[number];

/**
 * O veredito que o diário guardou, de UMA fonte (`code_review` em apply, `judge` em workflow). Texto, não enum, como `kind`:
 * uma fonte ou um status novo do motor aparece como veio. `status: "none"` é "aplica, mas esta execução não tem".
 */
export const runVerdictSchema = z.object({
  source: z.string(),
  status: z.string(),
  /** Só `code_review`. A revisão antiga pode ter sido podada: o id não garante que ainda abre. */
  reviewId: z.string().nullable().optional(),
  blocking: z.number().nullable().optional()
});

export const runItemSchema = z.object({
  runId: z.string(),
  projectId: z.string(),
  projectName: z.string(),
  // Texto, não enum: um tipo ou estado novo do motor aparece como veio e não derruba a lista inteira.
  kind: z.string(),
  state: z.string(),
  startedAt: z.string(),
  finishedAt: z.string().nullable(),
  /** Andando neste processo agora. Um diário "running" sem isso foi interrompido por uma queda. */
  live: z.boolean(),
  interrupted: z.boolean(),
  changesApplied: z.boolean(),
  reverted: z.boolean(),
  canRevert: z.boolean(),
  revertsRunId: z.string().nullable(),
  error: z.string().nullable(),
  operations: z.number(),
  pending: z.number(),
  notApplied: z.number(),
  tokens: z.number().nullable(),
  trigger: z.string().nullable().optional(),
  triggerDetail: z.string().nullable().optional(),
  routineId: z.string().nullable().optional(),
  routineName: z.string().nullable().optional(),
  /**
   * Nulo: o tipo não tem veredito ("não se aplica"). Ausente: motor anterior a este campo, sem dado. Os dois são diferentes de
   * `status: "none"`, que é "aplica, mas esta execução não tem".
   */
  verdict: runVerdictSchema.nullable().optional()
});

export type RunVerdict = z.infer<typeof runVerdictSchema>;

/**
 * Tempo típico de execuções parecidas (mesmo projeto e tipo), nunca previsão de uma execução. Com poucas amostras vem só a
 * contagem (`insufficient`) e os números ficam de fora: ausência não é zero.
 */
export const runDurationSchema = z.object({
  projectId: z.string(),
  kind: z.string(),
  samples: z.number(),
  /** `ok` ou `insufficient`; texto, para um valor novo do motor não derrubar a lista. */
  status: z.string(),
  medianMs: z.number().optional(),
  p25Ms: z.number().optional(),
  p75Ms: z.number().optional()
});

export const runListSchema = z.object({
  runs: z.array(runItemSchema),
  nextCursor: z.string().nullable(),
  summary: z.object({
    total: z.number(),
    running: z.number(),
    awaitingApproval: z.number(),
    completed: z.number(),
    failed: z.number()
  }),
  /** Só a primeira página traz; ausente também num motor anterior a este campo. */
  durations: z.array(runDurationSchema).optional()
});

/**
 * Quantas execuções terminaram de cada jeito por dia ou semana (`run.outcomes`), contado pelo motor sobre todo o recorte. Só terminadas
 * (concluída, com ressalvas, com falha); contagem, nunca taxa. Conferido contra `contracts/fixtures/runs/run-outcomes.json`.
 */
export const runOutcomeBucketSchema = z.object({
  /** O primeiro dia do balde (`yyyy-MM-dd`, no fuso enviado); numa semana, a segunda-feira. */
  start: z.string(),
  completed: z.number(),
  completedWithLimitations: z.number(),
  failed: z.number()
});

export const runOutcomesSchema = z.object({
  /** `day` ou `week`; texto, para um valor novo do motor não derrubar a tela. */
  granularity: z.string(),
  utcOffsetMinutes: z.number(),
  /** Do recorte inteiro, inclusive o que ficou fora dos baldes por causa do teto. */
  totals: z.object({
    finished: z.number(),
    completed: z.number(),
    completedWithLimitations: z.number(),
    failed: z.number()
  }),
  /** Do mais antigo ao mais novo, sem buracos: um dia sem execução vem com zeros. */
  buckets: z.array(runOutcomeBucketSchema),
  /** Terminadas de semanas mais antigas que o teto de baldes: contam nos totais, não nos baldes. */
  outsideBuckets: z.number()
});

/** Contagens do diário, sem interpretação: a interface as transforma em frases. */
export const deliverySummarySchema = z.object({
  done: z.object({
    created: z.number(),
    updated: z.number(),
    removed: z.number(),
    reverted: z.number(),
    stepsCompleted: z.number(),
    stepsTotal: z.number(),
    actionsExecuted: z.number(),
    actionsTotal: z.number()
  }),
  /** Nulo quando a execução não registrou nenhuma verificação. */
  validated: z
    .object({
      total: z.number(),
      passed: z.number(),
      failed: z.number(),
      blocked: z.number(),
      notRun: z.number(),
      requiredNotPassed: z.number()
    })
    .nullable(),
  leftOut: z.object({
    notApplied: z.number(),
    pending: z.number(),
    conflicts: z.number(),
    actionsNotExecuted: z.number()
  })
});

/** Título e situação vêm dos dados sincronizados, nunca da ligação. */
export const runLinkSchema = z.object({
  integrationId: z.string(),
  /** Nulo quando a integração foi desvinculada do projeto. */
  provider: z.string().nullable(),
  kind: z.string(),
  externalId: z.string(),
  linkedAt: z.string(),
  /** Falso quando o item saiu do recorte da integração: a ligação fica, o conteúdo some. */
  available: z.boolean(),
  title: z.string().nullable(),
  status: z.string().nullable(),
  statusCategory: z.string().nullable()
});

export const runLinksResultSchema = z.object({ links: z.array(runLinkSchema) });

export const linkedItemSchema = z.object({
  integrationId: z.string(),
  provider: z.string().nullable(),
  kind: z.string(),
  externalId: z.string(),
  available: z.boolean(),
  title: z.string().nullable(),
  status: z.string().nullable(),
  statusCategory: z.string().nullable(),
  runs: z.array(z.object({ runId: z.string(), kind: z.string(), state: z.string(), startedAt: z.string() }))
});

export const linkedItemsResultSchema = z.object({ items: z.array(linkedItemSchema) });

export const runDetailSchema = runItemSchema.extend({
  links: z.array(runLinkSchema),
  summary: deliverySummarySchema,
  operations: z.array(
    z.object({
      path: z.string(),
      op: z.string(),
      source: z.string(),
      status: z.string(),
      note: z.string().nullable()
    })
  ),
  steps: z.array(z.object({ id: z.string(), title: z.string(), status: z.string(), detail: z.string().nullable() })),
  notApplied: z.array(z.string()),
  pending: z.array(z.string()),
  evals: z.array(z.object({ id: z.string(), status: z.string(), required: z.boolean() })),
  actions: z.array(
    z.object({
      id: z.string(),
      kind: z.string(),
      summary: z.string(),
      target: z.string(),
      status: z.string(),
      /** `person` ou `rule`; nulo enquanto ninguém decidiu. `ruleId` só vem com `rule`. */
      approvedBy: z.string().nullable().default(null),
      ruleId: z.string().nullable().default(null)
    })
  ),
  model: z.object({ calls: z.number(), inputTokens: z.number(), outputTokens: z.number() }).nullable(),
  eventCount: z.number(),
  events: z.array(z.object({ seq: z.number(), type: z.string() }))
});

export type LinkedItemsResult = z.infer<typeof linkedItemsResultSchema>;
export type LinkedItem = z.infer<typeof linkedItemSchema>;
export type RunLink = z.infer<typeof runLinkSchema>;
export type RunItem = z.infer<typeof runItemSchema>;
export type RunList = z.infer<typeof runListSchema>;
export type RunDuration = z.infer<typeof runDurationSchema>;
export type RunOutcomeSeries = z.infer<typeof runOutcomesSchema>;
export type RunOutcomeBucket = z.infer<typeof runOutcomeBucketSchema>;
export type RunDetail = z.infer<typeof runDetailSchema>;
