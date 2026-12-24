import { z } from 'zod';

/**
 * O que a execução de um cenário deu num lado. Verde é `passed`, vermelho é `failed`, e todo o resto é "Sem dado":
 * nunca reprovação. `missing` quer dizer que a avaliação daquele lado não tem o resultado da execução observada.
 */
export const paritySideStateSchema = z.enum([
  'passed',
  'failed',
  'blocked',
  'inconclusive',
  'not_run',
  'running',
  'missing'
]);
export const paritySideCodeSchema = z.enum(['execution_missing', 'other_execution', 'scenario_missing']);
/** `agree` é verde nos dois lados; `diverge` é verde num e vermelho no outro. */
export const parityOutcomeSchema = z.enum(['agree', 'diverge', 'no_data']);
export const parityNoDataReasonSchema = z.enum([
  'both_failed',
  'legacy_not_observed',
  'modern_not_observed',
  'neither_observed'
]);

const parityScenarioSideSchema = z.object({ state: paritySideStateSchema, code: paritySideCodeSchema.nullable() });

const parityObservedSideSchema = z.object({
  projectId: z.string(),
  assessmentId: z.string(),
  planHash: z.string(),
  runId: z.string()
});

const parityScenarioOutcomeSchema = z.object({
  id: z.string(),
  title: z.string(),
  legacyCapabilityId: z.string(),
  modernCapabilityId: z.string(),
  legacy: parityScenarioSideSchema,
  modern: parityScenarioSideSchema,
  outcome: parityOutcomeSchema,
  reason: parityNoDataReasonSchema.nullable()
});

/** A observação que vale para um par: o desfecho de cada cenário, lido das duas execuções. Sem nota e sem percentual. */
export const parityObservationSchema = z.object({
  id: z.string(),
  sequence: z.number(),
  scenariosHash: z.string(),
  legacy: parityObservedSideSchema,
  modern: parityObservedSideSchema,
  author: z.string(),
  requestedAt: z.string(),
  state: z.enum(['running', 'finished']),
  scenarios: z.array(parityScenarioOutcomeSchema),
  /** Por par de capacidades: `passed` conta os cenários que concordam e `failed` os que divergem. */
  facts: z.array(z.object({ legacy: z.string(), modern: z.string(), passed: z.number(), failed: z.number() })),
  totals: z.object({ agree: z.number(), diverge: z.number(), noData: z.number() }),
  blindSpots: z.array(z.object({ kind: z.string(), detail: z.string(), where: z.string().nullable() })).min(1)
});

/** Os cenários que o agente gravou no projeto moderno, já conferidos pelo motor. */
export const parityScenariosSchema = z.object({
  path: z.string(),
  valid: z.boolean(),
  /** O que a pessoa aprova ao mandar executar; nulo quando o arquivo não passa na conferência. */
  hash: z.string().nullable(),
  scenarios: z.array(
    z.object({
      id: z.string(),
      title: z.string(),
      legacyCapabilityId: z.string(),
      modernCapabilityId: z.string(),
      steps: z.number(),
      writes: z.number()
    })
  ),
  problems: z.array(z.object({ code: z.string(), where: z.string(), message: z.string() }))
});

/** A resposta de `modernization.parity.observation` e de `modernization.parity.observe`. */
export const modernizationParityObservationSchema = z.object({
  scenarios: parityScenariosSchema.nullable(),
  observation: parityObservationSchema.nullable(),
  /** Falso quando os cenários mudaram depois da observação; nulo quando falta um dos dois. */
  current: z.boolean().nullable()
});

export type ParityObservation = z.infer<typeof parityObservationSchema>;
export type ParityScenarios = z.infer<typeof parityScenariosSchema>;
export type ModernizationParityObservation = z.infer<typeof modernizationParityObservationSchema>;
