import { z } from 'zod';

import { projectTimelineSourceSchema } from './timeline';

/**
 * Um passo que o Spock viu na sessão. `link` diz como o passo foi ligado a ela: `exact` (pela conexão ou por um id de
 * revisão da sessão) ou `window` (só por projeto e horário). Campos que o registro de origem não guarda vêm nulos.
 */
export const traceStepSchema = z.object({
  id: z.string(),
  at: z.string(),
  kind: z.string(),
  name: z.string(),
  outcome: z.string(),
  ms: z.number().nullable(),
  ref: z.string().nullable(),
  link: z.string(),
  items: z.number().nullable(),
  tokens: z.number().nullable(),
  version: z.string().nullable(),
  tree: z.string().nullable()
});

export const traceTaskSchema = z.object({ kind: z.string(), risk: z.string() });

/** Os passos do pedido de tarefa (`planned`), os obrigatórios (`required`) e os que o Spock viu acontecer (`done`). */
export const tracePlanSchema = z.object({
  planned: z.array(z.string()),
  required: z.array(z.string()),
  done: z.array(z.string())
});

/** `signal` é `root_cause_fix` ou `none`; `proposed` é quantos candidatos de conhecimento a sessão propôs. */
export const traceLessonSchema = z.object({ signal: z.string(), proposed: z.number() });

/**
 * `state` e `gaps` são calculados na hora, nunca gravados. `task` e `plan` são nulos quando a sessão não recebeu um
 * pedido de tarefa do Spock.
 */
export const executionTraceSchema = z.object({
  connectionId: z.string(),
  client: z.string().nullable(),
  origin: z.string(),
  openedAt: z.string(),
  lastActivityAt: z.string(),
  task: traceTaskSchema.nullable(),
  plan: tracePlanSchema.nullable(),
  steps: z.array(traceStepSchema),
  state: z.string(),
  gaps: z.array(z.string()),
  lesson: traceLessonSchema,
  /** O id da tarefa do ciclo que a sessão tocou; ausente quando ela não chamou as ferramentas da tarefa. */
  traceId: z.string().nullable().optional(),
  /** A tarefa tem o registro da passagem ao agente; ausente quando não há `traceId`. */
  handoffRecorded: z.boolean().nullable().optional(),
  /** O Boot cujo handoff abriu a tarefa do ciclo; ausente quando a tarefa não nasceu de um Boot. */
  originBootId: z.string().nullable().optional(),
  /** O registro desse Boot ainda existe; ausente quando não há Boot de origem ou o registro não pôde ser lido. */
  originBootFound: z.boolean().nullable().optional(),
  /** Quando o Boot de origem foi uma retomada, o Boot interrompido que ele recuperou. */
  originBootRecoversId: z.string().nullable().optional(),
  /** Quando o Boot de origem foi interrompido e depois retomado, o Boot que o recuperou. */
  originBootRecoveredById: z.string().nullable().optional()
});

/** Só id, tipo, estado, data e contagem: nunca título nem texto. `reappeared` é nulo quando as entregas não puderam ser lidas. */
export const traceLessonEntrySchema = z.object({
  entryId: z.string(),
  kind: z.string(),
  state: z.string(),
  approvedAt: z.string(),
  reappeared: z.number().nullable(),
  lastReappearedAt: z.string().nullable()
});

/** `reappearedApproved` é nulo (nunca zero) quando as entregas de contexto não puderam ser lidas. */
export const traceLessonsSchema = z.object({
  limit: z.number(),
  proposed: z.number(),
  waiting: z.number(),
  approved: z.number(),
  rejected: z.number(),
  reappearedApproved: z.number().nullable(),
  entries: z.array(traceLessonEntrySchema)
});

/** `lessons` é nulo quando o registro de conhecimento não pôde ser lido. `notCovered` é o que a projeção não vê. */
export const executionTracesSchema = z.object({
  schema: z.string(),
  projectId: z.string(),
  generatedAt: z.string(),
  traces: z.array(executionTraceSchema),
  sources: z.array(projectTimelineSourceSchema),
  notCovered: z.array(z.string()),
  lessons: traceLessonsSchema.nullable()
});

export type TraceStep = z.infer<typeof traceStepSchema>;
export type ExecutionTrace = z.infer<typeof executionTraceSchema>;
export type TraceLessons = z.infer<typeof traceLessonsSchema>;
export type ExecutionTraces = z.infer<typeof executionTracesSchema>;
