import { z } from 'zod';

/**
 * Avaliação final da entrega (`quality.delivery.evaluate`). Os indicadores vêm separados, sem nota única, e cada um diz o
 * método, as fontes e os limites. Tudo o que o motor fecha em vocabulário (estado, status de gate, tipo de risco) chega como
 * texto: um valor que esta tela ainda não conhece aparece como veio, em vez de a resposta inteira ser recusada.
 * A tela única do ciclo (`features/engineering-cycle`) consome este contrato na etapa Qualidade.
 */

// O motor declara `Hash` anulável: revisão de ramo ou de commit não tem árvore de trabalho para resumir, e a resposta não pode ser recusada por isso.
export const deliverySourceSchema = z.object({ kind: z.string(), id: z.string(), hash: z.string().nullable() });

export const deliveryEvidenceSchema = z.object({
  kind: z.string(),
  ref: z.string(),
  path: z.string().nullable(),
  line: z.number().nullable(),
  note: z.string()
});

export const deliveryCountedSchema = z.object({ key: z.string(), count: z.number() });

/** O que todo indicador carrega: valor (em cada tipo), método com versão, fontes, evidência e limites. */
const indicatorBase = {
  id: z.string(),
  name: z.string(),
  /** `measured`, `not_measurable` (faltou insumo; nunca zero) ou `not_implemented`. */
  state: z.string(),
  reason: z.string().nullable(),
  method: z.string(),
  sources: z.array(deliverySourceSchema),
  evidence: z.array(deliveryEvidenceSchema),
  limitations: z.array(z.string())
};

export const deliveryCoverageSchema = z.object({
  ...indicatorBase,
  total: z.number(),
  covered: z.number(),
  ratio: z.number().nullable(),
  criteriaOrigin: z.string().nullable(),
  items: z.array(
    z.object({ id: z.string(), text: z.string(), covered: z.boolean(), basis: z.string(), reason: z.string() })
  )
});

export const deliveryPlanSchema = z.object({
  ...indicatorBase,
  steps: z.number(),
  mappable: z.number(),
  touched: z.number(),
  ratio: z.number().nullable(),
  stepResults: z.array(z.object({ id: z.string(), title: z.string(), state: z.string(), files: z.array(z.string()) })),
  extraScope: z.array(z.string()),
  ignored: z.array(z.string())
});

export const deliveryTestsSchema = z.object({
  ...indicatorBase,
  /** `failed`, `passed` ou `tests_not_observed`: sem execução observada, nada se infere sobre a qualidade. */
  execution: z.string(),
  runs: z.array(z.object({ id: z.string(), kind: z.string(), state: z.string() })),
  productionFilesChanged: z.number(),
  productionWithTest: z.number(),
  pairRatio: z.number().nullable(),
  productionWithoutTest: z.array(z.string()),
  testFilesChanged: z.number(),
  deletedTestFiles: z.array(z.string()),
  regressionFindings: z.array(z.string())
});

export const deliveryCodeSchema = z.object({
  ...indicatorBase,
  findings: z.number(),
  open: z.number(),
  resolved: z.number(),
  byRule: z.array(deliveryCountedSchema),
  bySeverity: z.array(deliveryCountedSchema),
  byConfidence: z.array(deliveryCountedSchema),
  judges: z.array(z.object({ id: z.string(), verdict: z.string(), deterministic: z.boolean() }))
});

export const deliveryRiskSchema = z.object({
  ...indicatorBase,
  total: z.number(),
  byKind: z.array(deliveryCountedSchema),
  items: z.array(z.object({ kind: z.string(), ref: z.string(), description: z.string() }))
});

export const deliveryConfidenceSchema = z.object({
  ...indicatorBase,
  /** `low`, `medium` ou `high`: quanto esta avaliação merece ser levada a sério, não a chance de a entrega estar certa. */
  level: z.string(),
  measurable: z.number(),
  ofIndicators: z.number(),
  factors: z.array(z.object({ name: z.string(), effect: z.string(), detail: z.string() }))
});

export const deliverySimilaritySchema = z.object(indicatorBase);

export const deliveryGateSchema = z.object({
  id: z.string(),
  name: z.string(),
  indicator: z.string(),
  /** `passed`, `needs_input` ou `blocked`. */
  status: z.string(),
  /** `informative`, `warning` ou `blocking`: o que a falha faz. */
  mode: z.string(),
  /** Gate do piso: o projeto não o afrouxa. */
  mandatory: z.boolean(),
  /** `engine` (padrão) ou `project` (ajustado no spock.yaml). */
  source: z.string(),
  observed: z.string(),
  limit: z.string(),
  why: z.string()
});

export const deliveryGatesSchema = z.object({
  outcome: z.string(),
  /** Impede a conclusão automática da tarefa pelo Spock; não bloqueia PR nem merge no provedor. */
  blocksAutomaticCompletion: z.boolean(),
  results: z.array(deliveryGateSchema),
  policyIssues: z.array(z.object({ gateId: z.string(), code: z.string(), message: z.string() })),
  policySource: z.string()
});

export const deliveryEvaluationSchema = z.object({
  contract: z.string(),
  methodVersion: z.string(),
  reviewId: z.string(),
  /** `fresh`, `stale`, `unknown` ou `not_applicable`. */
  freshness: z.string(),
  inputsHash: z.string(),
  indicators: z.object({
    coverage: deliveryCoverageSchema,
    plan: deliveryPlanSchema,
    tests: deliveryTestsSchema,
    code: deliveryCodeSchema,
    risk: deliveryRiskSchema,
    confidence: deliveryConfidenceSchema,
    similarity: deliverySimilaritySchema
  }),
  gates: deliveryGatesSchema,
  opinions: z.array(
    z.object({ judgeId: z.string(), independence: z.string(), verdict: z.string(), reason: z.string() })
  ),
  limitations: z.array(z.string())
});

export const deliveryEvaluationResultSchema = z.object({ evaluation: deliveryEvaluationSchema });

export type DeliveryEvaluation = z.infer<typeof deliveryEvaluationSchema>;
