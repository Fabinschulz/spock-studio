import { z } from 'zod';

/**
 * O plano de várias tarefas (métodos `planning.*` do motor): grafo de dependências com a evidência de cada aresta, classificação por
 * tarefa, fases derivadas do conteúdo, estratégia de paralelismo e riscos. O plano é versionado e a aprovação é ligada ao hash do conteúdo.
 * `basis` separa o que é fato (`declared`: veio do tracker; `observed`: conferido no projeto) do palpite (`inferred`).
 */

export const planEvidenceSchema = z.object({
  kind: z.string(),
  basis: z.enum(['declared', 'observed', 'inferred']),
  detail: z.string()
});

/** Uma faixa nomeada de força do caminho no mapa, nunca probabilidade. */
export const impactStrengthSchema = z.enum(['strong', 'probable', 'possible']);

/** Um arquivo que o mapa do índice alcançou: a distância (1 é dependente direto) e a força do caminho. */
export const planImpactFileSchema = z.object({
  path: z.string(),
  distance: z.number().int().min(1),
  strength: impactStrengthSchema
});

/** O que o mapa não vê para os arquivos da tarefa; `where` é um arquivo ou uma linguagem, quando há. */
export const planBlindSpotSchema = z.object({
  kind: z.string(),
  detail: z.string(),
  where: z.string().nullable()
});

/** Profundidade, corte e arquivos velhos da leitura do mapa: um dependente a dois saltos não é o mesmo achado que um direto. */
export const planReachSchema = z.object({
  depth: z.number().int().min(1),
  graphRevision: z.number().nullable(),
  omitted: z.number().int().min(0),
  staleChecked: z.boolean(),
  staleFiles: z.number().int().min(0),
  dependents: z.array(planImpactFileSchema)
});

/**
 * O impacto que o Spock leu do mapa, como o plano técnico e o mapa de impacto do ciclo o carregam: os testes a rodar, os pontos cegos
 * (o motor nunca os deixa vazios), o alcance e os dependentes com distância e força.
 */
export const itemImpactSchema = z.object({
  reach: planReachSchema,
  tests: z.array(planImpactFileSchema),
  blindSpots: z.array(planBlindSpotSchema)
});

export const planBlockerSchema = z.object({
  kind: z.string(),
  reason: z.string(),
  evidence: z.array(planEvidenceSchema)
});

export const planRiskSchema = z.object({
  kind: z.string(),
  level: z.enum(['low', 'medium', 'high']),
  detail: z.string(),
  evidence: z.array(planEvidenceSchema)
});

export const planEstimateSchema = z.object({
  status: z.enum(['estimated', 'not_estimated']),
  reason: z.string().nullable(),
  method: z.string().nullable(),
  samples: z.number(),
  hours: z.number().nullable(),
  low: z.number().nullable(),
  high: z.number().nullable()
});

/**
 * `blocked` nunca vira "pronta": falta informação, critério mínimo ou há dependência aberta fora da seleção. Tarefa já concluída no
 * tracker não tem classe própria: fica na lista `done` do conteúdo e fora de fases e cronograma.
 */
export const planClassificationSchema = z.enum(['dependent', 'related', 'independent', 'conflicting', 'blocked']);

export const planItemSchema = z.object({
  key: z.string(),
  title: z.string(),
  type: z.string(),
  priority: z.string(),
  area: z.string(),
  classification: planClassificationSchema,
  also: z.array(z.string()),
  reason: z.string(),
  evidence: z.array(planEvidenceSchema),
  blockers: z.array(planBlockerSchema),
  dependsOn: z.array(z.string()),
  enables: z.array(z.string()),
  conflictsWith: z.array(z.string()),
  relatedTo: z.array(z.string()),
  files: z.object({
    cited: z.array(z.string()),
    citedMissing: z.array(z.string()),
    probable: z.array(z.string()),
    impacted: z.array(z.string()),
    /** Os testes que o mapa liga aos arquivos citados. Ausente quando o mapa não foi lido (motor sem índice ou de antes do impacto). */
    tests: z.array(planImpactFileSchema).optional(),
    /** O que o mapa não vê. Presente em toda leitura do mapa, nunca vazio; ausente só quando o mapa não foi lido. */
    blindSpots: z.array(planBlindSpotSchema).optional(),
    reach: planReachSchema.optional()
  }),
  modules: z.array(z.string()),
  parallel: z.object({ allowed: z.boolean(), reason: z.string() }),
  risks: z.array(planRiskSchema),
  estimate: planEstimateSchema
});

export const planEdgeSchema = z.object({
  from: z.string(),
  to: z.string(),
  kind: z.string(),
  /** `true`: `from` precisa terminar antes de `to`. `false`: ligação sem ordem (relacionadas ou conflitantes). */
  ordered: z.boolean(),
  conflict: z.boolean(),
  evidence: z.array(planEvidenceSchema)
});

export const planPhaseSchema = z.object({
  index: z.number(),
  title: z.string(),
  reason: z.string(),
  items: z.array(z.string()),
  groups: z.array(z.object({ area: z.string(), items: z.array(z.string()) }))
});

export const planStepSchema = z.object({
  index: z.number(),
  phase: z.number(),
  mode: z.enum(['parallel', 'sequence']),
  items: z.array(z.string()),
  reason: z.string(),
  checks: z.array(z.string()),
  evidence: z.array(planEvidenceSchema)
});

export const planContentSchema = z.object({
  inputHash: z.string(),
  selection: z.array(z.string()),
  items: z.array(planItemSchema),
  edges: z.array(planEdgeSchema),
  cycles: z.array(z.object({ keys: z.array(z.string()), evidence: z.array(planEvidenceSchema) })),
  phases: z.array(planPhaseSchema),
  blocked: z.array(z.string()),
  done: z.array(z.string()),
  schedule: z.object({
    maxParallel: z.number(),
    isolation: z.object({ available: z.boolean(), reason: z.string() }),
    steps: z.array(planStepSchema)
  }),
  risks: z.array(planRiskSchema),
  estimate: planEstimateSchema,
  code: z.object({ indexed: z.boolean(), limitations: z.array(z.string()) }),
  limitations: z.array(z.string())
});

export const planStatusSchema = z.enum(['proposed', 'approved', 'superseded']);

const planInputItemSchema = z.object({
  key: z.string(),
  title: z.string(),
  type: z.string(),
  priority: z.string(),
  status: z.string(),
  statusCategory: z.string(),
  text: z.string(),
  labels: z.array(z.string()),
  components: z.array(z.string()),
  parentKey: z.string().nullable(),
  subtasks: z.array(z.string()),
  links: z.array(
    z.object({
      type: z.string(),
      direction: z.enum(['outward', 'inward']),
      key: z.string(),
      status: z.string().nullable(),
      statusCategory: z.string()
    })
  ),
  criteria: z.array(z.string())
});

export const planVersionSchema = z.object({
  contract: z.literal('planning.plan.v1'),
  planId: z.string(),
  projectId: z.string(),
  version: z.number(),
  parentVersion: z.number().nullable(),
  status: planStatusSchema,
  contentHash: z.string(),
  createdAt: z.string(),
  approvedAt: z.string().nullable(),
  approvedHash: z.string().nullable(),
  supersededBy: z.number().nullable(),
  input: z.object({
    items: z.array(planInputItemSchema),
    options: z.object({
      maxParallel: z.number(),
      history: z.array(z.object({ type: z.string(), hours: z.number() }))
    })
  }),
  content: planContentSchema,
  events: z.array(z.object({ at: z.string(), status: planStatusSchema, note: z.string() }))
});

/** Resumo de uma versão para a lista de histórico: sem o conteúdo inteiro. */
export const planVersionSummarySchema = z.object({
  planId: z.string(),
  version: z.number(),
  parentVersion: z.number().nullable(),
  status: planStatusSchema,
  contentHash: z.string(),
  createdAt: z.string(),
  approvedAt: z.string().nullable(),
  supersededBy: z.number().nullable(),
  selection: z.array(z.string()),
  blocked: z.number(),
  phases: z.number()
});

/** `planning.analyze` e `planning.adjust`: `created: false` quando o pedido repetido devolveu a versão que já existia. */
export const planningOutcomeResultSchema = z.object({ plan: planVersionSchema, created: z.boolean() });

/** `planning.get` e `planning.approve`. */
export const planningPlanResultSchema = z.object({ plan: planVersionSchema });

export const planningVersionsResultSchema = z.object({ versions: z.array(planVersionSummarySchema) });

export type PlanVersion = z.infer<typeof planVersionSchema>;
export type PlanContent = z.infer<typeof planContentSchema>;
export type PlanItem = z.infer<typeof planItemSchema>;
export type PlanVersionSummary = z.infer<typeof planVersionSummarySchema>;
