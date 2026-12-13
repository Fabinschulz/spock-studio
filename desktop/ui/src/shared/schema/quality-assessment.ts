import { z } from 'zod';

import { snapshotOf } from './run';

/**
 * Avaliação do sistema em execução (`quality.assessment.*`). Tudo o que o motor fecha em vocabulário (tipo de ambiente,
 * estado de etapa, origem) chega como texto: um valor que esta tela ainda não conhece aparece como veio, em vez de a
 * resposta inteira ser recusada.
 */

export const assessmentPinnedHostSchema = z.object({
  host: z.string(),
  addresses: z.array(z.string()),
  publicAllowed: z.boolean()
});

export const assessmentEnvironmentSchema = z.object({
  kind: z.string(),
  baseUrl: z.string(),
  allowedOrigins: z.array(z.string()),
  readOnlyOrigins: z.array(z.string()),
  allowPrivateNetwork: z.boolean(),
  pinned: z.array(assessmentPinnedHostSchema)
});

export const assessmentSourceSchema = z.object({
  state: z.string(),
  branch: z.string().nullable(),
  commit: z.string().nullable(),
  dirty: z.boolean().nullable()
});

export const assessmentCheckSchema = z.object({
  at: z.string(),
  reachable: z.boolean(),
  status: z.number().nullable(),
  finalUrl: z.string().nullable(),
  redirects: z.array(z.object({ status: z.number(), from: z.string(), to: z.string() })),
  /** `none`, `challenge` ou `login_redirect`: um indício com critério, não uma certeza. */
  authenticationHint: z.string(),
  problemCode: z.string().nullable(),
  problem: z.string().nullable()
});

export const assessmentStageSchema = z.object({
  name: z.string(),
  state: z.string(),
  reason: z.string().nullable()
});

export const assessmentSchema = z.object({
  contract: z.string(),
  id: z.string(),
  projectId: z.string(),
  createdAt: z.string(),
  updatedAt: z.string(),
  state: z.string(),
  environment: assessmentEnvironmentSchema,
  source: assessmentSourceSchema,
  check: assessmentCheckSchema,
  stages: z.array(assessmentStageSchema),
  limitations: z.array(z.string())
});

/** O motor diz só se há credencial e até quando: o usuário e a senha nunca voltam. */
export const assessmentCredentialsSchema = z.object({ provided: z.boolean(), expiresAt: z.string().nullable() });

export const assessmentViewSchema = z.object({
  assessment: assessmentSchema,
  credentials: assessmentCredentialsSchema
});

export const assessmentSummarySchema = z.object({
  id: z.string(),
  createdAt: z.string(),
  updatedAt: z.string(),
  state: z.string(),
  kind: z.string(),
  baseUrl: z.string(),
  /** O estado da etapa do ambiente. */
  environment: z.string(),
  problem: z.string().nullable()
});

export const assessmentListSchema = z.object({ assessments: z.array(assessmentSummarySchema) });

export const assessmentRemovedSchema = z.object({ removed: z.boolean() });

// ---- o mapa do sistema ----

export const surfaceItemSchema = z.object({
  /** `page`, `redirect`, `layout`, `endpoint` ou `broken_link`. */
  kind: z.string(),
  framework: z.string(),
  path: z.string().nullable(),
  file: z.string().nullable(),
  line: z.number(),
  /** `code` (lido do projeto) ou `observed` (visto na aplicação aberta). Um item nunca mistura as duas. */
  origin: z.string(),
  method: z.string().nullable(),
  resolved: z.boolean(),
  expression: z.string().nullable(),
  component: z.string().nullable(),
  module: z.string().nullable(),
  target: z.string().nullable(),
  partial: z.boolean(),
  evidence: z.string(),
  title: z.string().nullable(),
  from: z.string().nullable()
});

export const surfaceCountsSchema = z.object({
  pages: z.number(),
  redirects: z.number(),
  layouts: z.number(),
  endpoints: z.number(),
  unresolved: z.number(),
  partial: z.number(),
  observed: z.number(),
  brokenLinks: z.number()
});

export const surfaceObservationSchema = z.object({
  at: z.string(),
  pagesVisited: z.number(),
  maxPages: z.number(),
  maxDepth: z.number(),
  truncated: z.boolean(),
  unreadable: z.number(),
  otherOrigins: z.number()
});

export const surfaceComparisonSchema = z.object({
  confirmed: z.array(z.string()),
  declaredNotSeen: z.array(z.string()),
  seenNotDeclared: z.array(z.string()),
  notComparable: z.array(z.string())
});

export const surfaceMapSchema = z.object({
  contract: z.string(),
  assessmentId: z.string(),
  scannedAt: z.string(),
  filesOffered: z.number(),
  filesRead: z.number(),
  filesOverBudget: z.number(),
  counts: surfaceCountsSchema,
  items: z.array(surfaceItemSchema),
  limitations: z.array(z.string()),
  observation: surfaceObservationSchema.nullable(),
  comparison: surfaceComparisonSchema.nullable()
});

/** `null` quando o mapa ainda não foi lido. */
export const surfaceMapResultSchema = z.object({ map: surfaceMapSchema.nullable() });

// ---- o plano de testes ----

export const planLocatorSchema = z.object({
  by: z.string(),
  role: z.string().nullable().optional(),
  value: z.string()
});

export const planStepSchema = z.object({
  kind: z.string(),
  target: planLocatorSchema.nullable(),
  text: z.string().nullable(),
  secret: z.string().nullable(),
  path: z.string().nullable(),
  method: z.string().nullable(),
  status: z.number().nullable(),
  /** Só no passo `request` (testes de API): o motor omite o que não existe, por isso são opcionais. */
  auth: z.string().nullish(),
  body: z.string().nullish(),
  shape: z.array(z.object({ path: z.string(), type: z.string() })).nullish()
});

export const planScenarioSchema = z.object({
  id: z.string(),
  title: z.string(),
  steps: z.array(planStepSchema),
  writes: z.array(z.object({ method: z.string(), path: z.string() })),
  // Por que o cenário existe. O motor omite o que está vazio, e um plano escrito antes destes campos segue lendo.
  objective: z.string().optional(),
  criticality: z.string().optional(),
  risk: z.string().optional(),
  acceptance: z.array(z.string()).optional(),
  origin: z.string().optional()
});

export const storedPlanSchema = z.object({
  /** A impressão do plano já normalizado: a execução só roda o plano cujo hash foi aprovado. */
  hash: z.string(),
  at: z.string(),
  plan: z.object({ contract: z.string(), scenarios: z.array(planScenarioSchema) })
});

export const planProblemSchema = z.object({ code: z.string(), where: z.string(), message: z.string() });

/** Um plano recusado volta com todos os problemas de uma vez, e não como erro. */
export const planSubmissionSchema = z.object({
  accepted: z.boolean(),
  plan: storedPlanSchema.nullable(),
  problems: z.array(planProblemSchema)
});

/** Uma aprovação do plano, guardada como foi: nunca é alterada depois. `changes` é nulo na primeira versão. */
export const assessmentPlanVersionSchema = z.object({
  number: z.number(),
  hash: z.string(),
  approvedAt: z.string(),
  scenarios: z.array(z.object({ id: z.string(), title: z.string(), hash: z.string() })),
  changes: z
    .object({ added: z.array(z.string()), removed: z.array(z.string()), changed: z.array(z.string()) })
    .nullish()
});

/** `versions` vem vazio quando nenhum plano foi aprovado ainda (ou de um motor anterior às versões). */
export const planResultSchema = z.object({
  plan: storedPlanSchema.nullable(),
  versions: z.array(assessmentPlanVersionSchema).default([])
});

/**
 * O plano que o agente da sessão gravou no projeto, conferido pelo motor com o mesmo validador. É só uma proposta: ler não
 * executa nem grava nada, e quem aprova é a pessoa. `plan` e `hash` são nulos quando o arquivo não é aceito.
 */
export const planProposalSchema = z.object({
  path: z.string(),
  plan: z.object({ contract: z.string(), scenarios: z.array(planScenarioSchema) }).nullable(),
  hash: z.string().nullable(),
  problems: z.array(planProblemSchema),
  valid: z.boolean()
});

/** `null` quando o projeto não tem plano gravado pelo agente. */
export const planProposalResultSchema = z.object({ proposal: planProposalSchema.nullable() });

// ---- a execução ----

export const executionStepSchema = z.object({
  index: z.number(),
  kind: z.string(),
  state: z.string(),
  code: z.string().nullable(),
  detail: z.string().nullable(),
  durationMs: z.number(),
  /** Só no passo `a11y`: o motor omite quando não existe, por isso é opcional. */
  accessibility: z
    .array(
      z.object({
        rule: z.string(),
        /** `passed`, `violated` ou `not_applicable`. */
        status: z.string(),
        checked: z.number(),
        violations: z.number(),
        findings: z.array(z.string())
      })
    )
    .nullish()
});

export const executionEvidenceSchema = z.object({
  id: z.string(),
  kind: z.string(),
  file: z.string(),
  sha256: z.string(),
  bytes: z.number(),
  stepIndex: z.number(),
  at: z.string()
});

export const executionScenarioSchema = z.object({
  scenarioId: z.string(),
  title: z.string(),
  /** `passed`, `failed`, `blocked`, `inconclusive` ou `not_run`. */
  state: z.string(),
  code: z.string().nullable(),
  reason: z.string().nullable(),
  /** De onde veio o problema, pela regra do motor sobre o código: `functional`, `infrastructure`, `timeout`, `authentication`, `data` ou `plan`. O motor omite quando o cenário passou ou não foi falha. */
  failureClass: z.string().nullish(),
  steps: z.array(executionStepSchema),
  evidence: z.array(executionEvidenceSchema),
  notes: z.array(z.string())
});

export const executionTimelineEventSchema = z.object({
  at: z.string(),
  /** `run_started`, `scenario_started`, `step_finished`, `scenario_finished`, `paused`, `resumed` ou `run_finished`. */
  kind: z.string(),
  scenarioId: z.string().nullish(),
  stepIndex: z.number().nullish(),
  state: z.string().nullish(),
  code: z.string().nullish()
});

export const executionSchema = z.object({
  contract: z.string(),
  assessmentId: z.string(),
  runId: z.string(),
  planHash: z.string(),
  state: z.string(),
  startedAt: z.string(),
  finishedAt: z.string().nullable(),
  code: z.string().nullable(),
  scenarios: z.array(executionScenarioSchema),
  totals: z.object({
    passed: z.number(),
    failed: z.number(),
    blocked: z.number(),
    inconclusive: z.number(),
    notRun: z.number()
  }),
  limitations: z.array(z.string()),
  /** O que aconteceu, na ordem, com o horário de cada coisa. Resultados gravados antes desta versão não têm. */
  timeline: z.array(executionTimelineEventSchema).nullish()
});

/** `paused` é a pausa pedida pela pessoa para a execução em curso: o passo que roda termina e o seguinte espera. */
export const executionResultSchema = z.object({ execution: executionSchema.nullable(), paused: z.boolean() });

export const pauseResultSchema = z.object({ paused: z.boolean() });

export const assessmentRunStartedSchema = z.object({ runId: z.string() });

/**
 * Um quadro da página que o motor tirou depois de um passo, para quem acompanha a execução. Vem só da memória do motor, com os
 * campos de texto cobertos; nunca é gravado nem entra no relatório. `seq` só cresce: serve para não pedir o mesmo quadro de novo.
 */
export const liveFrameSchema = z.object({
  seq: z.number(),
  scenarioId: z.string(),
  scenarioIndex: z.number(),
  stepIndex: z.number(),
  stepKind: z.string(),
  at: z.string(),
  /** O endereço da página, sem consulta nem fragmento. Nulo quando o adaptador não o informou. */
  url: z.string().nullable(),
  mime: z.string(),
  /** A imagem em base64. */
  data: z.string()
});

export const frameResultSchema = z.object({ frame: liveFrameSchema.nullable() });

/** A imagem (PNG) de uma evidência guardada, já conferida pelo motor com o hash do resultado. */
export const evidenceImageSchema = z.object({ mime: z.string(), sha256: z.string(), data: z.string() });

/** O comentário da pessoa sobre um passo. Já chega sem o valor da credencial de teste, que o motor troca por um marcador. */
export const evidenceCommentSchema = z.object({
  scenarioId: z.string(),
  stepIndex: z.number().int(),
  text: z.string(),
  at: z.string()
});

export const evidenceCommentsResultSchema = z.object({ comments: z.array(evidenceCommentSchema) });

export const evidenceCommentSetResultSchema = z.object({
  comments: z.array(evidenceCommentSchema),
  /** O motor cobriu o valor da credencial de teste no texto. */
  redacted: z.boolean()
});

/** Um arquivo que ficou de fora do pacote, e por quê. */
const packageOmissionSchema = z.object({ file: z.string(), reason: z.string() });

/** O que vai no pacote, antes de gravar nada. */
export const packagePreviewSchema = z.object({
  environmentKind: z.string(),
  /** O ambiente não é o desta máquina: as imagens podem mostrar dados pessoais de verdade. */
  nonLocal: z.boolean(),
  files: z.number().int(),
  images: z.number().int(),
  comments: z.number().int(),
  bytes: z.number(),
  folder: z.string(),
  omitted: z.array(packageOmissionSchema)
});

export const packagePreviewResultSchema = z.object({ package: packagePreviewSchema });

/** O zip gravado na pasta Downloads. */
export const packageResultSchema = z.object({
  fileName: z.string(),
  path: z.string(),
  bytes: z.number(),
  sha256: z.string(),
  files: z.number().int(),
  nonLocal: z.boolean(),
  omitted: z.array(packageOmissionSchema)
});

export const packageExportResultSchema = z.object({ package: packageResultSchema });

// ---- o relatório e o histórico ----

const totalsSchema = executionSchema.shape.totals;

/** O relatório da última execução, em Markdown, como o motor o gravou. Nulo enquanto a execução não terminou. */
export const assessmentReportSchema = z.object({
  markdown: z.string(),
  runId: z.string(),
  planHash: z.string(),
  state: z.string(),
  finishedAt: z.string().nullable()
});

export const reportResultSchema = z.object({ report: assessmentReportSchema.nullable() });

const surfaceRefSchema = z.object({
  kind: z.string(),
  path: z.string().nullable(),
  method: z.string().nullable(),
  file: z.string(),
  line: z.number()
});

export const historyItemSchema = z.object({
  id: z.string(),
  createdAt: z.string(),
  state: z.string(),
  kind: z.string(),
  baseUrl: z.string(),
  /** O estado da última execução; nulo quando a avaliação nunca foi executada. */
  executionState: z.string().nullable(),
  finishedAt: z.string().nullable(),
  totals: totalsSchema.nullable(),
  hasReport: z.boolean(),
  /** O veredito por regra (`approved`, `approved_with_caveats`, `inconclusive`, `rejected`); nulo sem execução terminada. */
  verdict: z.string().nullable().default(null),
  /** A taxa de aprovação (de 0 a 1); nula quando nenhum cenário passou, falhou ou ficou sem conclusão. */
  passRate: z.number().nullable().default(null)
});

/** Uma execução terminada na série de tendência: a última de uma avaliação. */
export const trendPointSchema = z.object({
  assessmentId: z.string(),
  finishedAt: z.string(),
  totals: totalsSchema,
  rate: z.number().nullable(),
  verdict: z.string()
});

/** Uma tela ou um endpoint do mapa com os três sinais de risco lado a lado. Não há nota que os some. */
export const coverageItemSchema = z.object({
  item: surfaceRefSchema,
  /** Quantas vezes o arquivo que declara o item mudou no git; nulo quando o git não foi lido. */
  changes: z.number().nullable(),
  hasScenario: z.boolean(),
  /** O pior resultado entre os cenários que percorrem o item, ou `none`. */
  lastResult: z.string(),
  covered: z.boolean(),
  scenarioIds: z.array(z.string())
});

export const coverageSummarySchema = z.object({
  total: z.number(),
  withScenario: z.number(),
  covered: z.number(),
  pages: z.number(),
  pagesCovered: z.number(),
  endpoints: z.number(),
  endpointsCovered: z.number(),
  outOfCalculation: z.number(),
  rate: z.number().nullable()
});

/** A cobertura do mapa (QD-13) de uma avaliação de referência: a mais recente do projeto com o mapa de rotas lido. */
export const historyCoverageSchema = z.object({
  assessmentId: z.string(),
  mapScannedAt: z.string(),
  /** O plano gravado é o que rodou na última execução; falso zera a cobertura. */
  resultsValid: z.boolean(),
  formula: z.string(),
  summary: coverageSummarySchema,
  items: z.array(coverageItemSchema),
  itemsShown: z.number(),
  changes: z.object({ read: z.boolean(), commits: z.number(), complete: z.boolean() }),
  limitations: z.array(z.string())
});

/** As contagens e a tendência saem do que está gravado; a cobertura e os sinais de risco, do mapa de rotas, do plano e do git. */
export const historySchema = z.object({
  counts: z.object({
    assessments: z.number(),
    open: z.number(),
    cancelled: z.number(),
    executed: z.number(),
    scenarios: totalsSchema
  }),
  items: z.array(historyItemSchema),
  /** As execuções terminadas, da mais antiga à mais nova. O gráfico só aparece com `trendMinimum` delas (QD-16). */
  trend: z.array(trendPointSchema).default([]),
  trendMinimum: z.number().default(10),
  passRateFormula: z.string().default(''),
  coverage: historyCoverageSchema.nullable().default(null)
});

export const historyResultSchema = z.object({ history: historySchema });

// ---- os dados de teste (`quality.assessment.data.*`) ----

/** O banco que a pessoa marcou como de teste. O Spock só escreve nele, e só pelo plano de dados que ela aprovar. */
export const dataTargetSchema = z.object({
  connectionId: z.string(),
  markedAsTest: z.boolean(),
  /** `database`, `schema`, `tenant` ou `shared` (nada separa os dados de teste dos demais). */
  isolation: z.string(),
  note: z.string().nullable(),
  markedAt: z.string()
});

const dataValueSchema = z.object({
  /** `literal`, `null` ou `ref` (o valor de uma coluna de uma operação anterior). */
  kind: z.string(),
  value: z.string().nullable(),
  op: z.string().nullable(),
  column: z.string().nullable()
});

export const dataOperationSchema = z.object({
  id: z.string(),
  kind: z.string(),
  table: z.string(),
  fields: z.array(z.object({ column: z.string(), value: dataValueSchema }))
});

export const storedDataPlanSchema = z.object({
  hash: z.string(),
  at: z.string(),
  plan: z.object({ contract: z.string(), operations: z.array(dataOperationSchema) })
});

export const inventoryEntrySchema = z.object({
  seq: z.number(),
  opId: z.string(),
  table: z.string(),
  /** A chave da linha criada; nunca um valor de coluna comum. */
  key: z.array(z.object({ column: z.string(), value: z.string() })),
  /** `pending`, `created`, `cleaned`, `missing`, `cleanup_failed` ou `failed`. */
  state: z.string(),
  code: z.string().nullable(),
  at: z.string()
});

export const dataInventorySchema = z.object({
  contract: z.string(),
  assessmentId: z.string(),
  connectionId: z.string(),
  engine: z.string(),
  isolation: z.string(),
  note: z.string().nullable(),
  runId: z.string().nullable(),
  planHash: z.string(),
  startedAt: z.string(),
  cleanupFinishedAt: z.string().nullable(),
  prepareCode: z.string().nullable(),
  cleanupCode: z.string().nullable(),
  entries: z.array(inventoryEntrySchema),
  remaining: z.number(),
  created: z.number(),
  cleaned: z.number()
});

export const dataViewSchema = z.object({
  target: dataTargetSchema.nullable(),
  engine: z.string().nullable(),
  isolationStatement: z.string().nullable(),
  /** O banco é de rede: a escrita pede usuário e senha de escrita, separados da senha de leitura. */
  writeCredentialRequired: z.boolean(),
  writeCredentials: assessmentCredentialsSchema,
  plan: storedDataPlanSchema.nullable(),
  inventory: dataInventorySchema.nullable(),
  /** Linhas que a limpeza ainda pode apagar. */
  cleanable: z.number(),
  limitations: z.array(z.string())
});

export const dataViewResultSchema = z.object({ data: dataViewSchema });

export const dataColumnSchema = z.object({
  name: z.string(),
  type: z.string(),
  /** `integer`, `decimal`, `boolean`, `text`, `date`, `timestamp`, `uuid` ou `unsupported`. */
  category: z.string(),
  nullable: z.boolean(),
  primaryKey: z.boolean(),
  hasDefault: z.boolean(),
  computed: z.boolean(),
  sensitive: z.boolean()
});

export const dataSchemaResultSchema = z.object({
  schema: z.object({
    engine: z.string(),
    tables: z.array(z.object({ name: z.string(), columns: z.array(dataColumnSchema), key: z.array(dataColumnSchema) }))
  })
});

/** Um plano de dados recusado volta com todos os problemas de uma vez, e não como erro. */
export const dataPlanSubmissionSchema = z.object({
  accepted: z.boolean(),
  plan: storedDataPlanSchema.nullable(),
  problems: z.array(planProblemSchema)
});

// ---- regressão pelo diff ----

const changedSurfaceSchema = z.object({ item: surfaceRefSchema, reason: z.string(), changedFile: z.string() });

/** Um item afetado pela mudança, com o que o motor sabe dele e de onde: `fact` foi lido, `inference` foi deduzido. */
const impactItemSchema = z.object({
  item: surfaceRefSchema,
  reason: z.string(),
  changedFile: z.string(),
  nature: z.string(),
  confidence: z.string(),
  sources: z.array(z.string()),
  /** Vazio é lacuna de cobertura: nada no plano percorre o item. */
  scenarioIds: z.array(z.string())
});

/** O que rodar de novo e o que mudou sem cenário, calculado na hora pelo motor a partir do diff e do mapa: nada é guardado. */
export const regressionSchema = z.object({
  contract: z.string(),
  assessmentId: z.string(),
  at: z.string(),
  source: z.string(),
  base: z.string().nullable(),
  planHash: z.string().nullable(),
  mapScannedAt: z.string(),
  changedFiles: z.number(),
  changed: z.array(changedSurfaceSchema),
  rerun: z.array(
    z.object({
      scenarioId: z.string(),
      title: z.string(),
      strength: z.string(),
      because: z.array(changedSurfaceSchema)
    })
  ),
  untouched: z.array(z.string()),
  uncovered: z.array(z.object({ item: surfaceRefSchema, reason: z.string() })),
  limitations: z.array(z.string()),
  impact: z.array(impactItemSchema).default([]),
  /** Itens que mudaram com o caminho montado em execução: a natureza do impacto é desconhecida, e isso vira pergunta. */
  unknown: z.array(surfaceRefSchema).default([])
});

export const regressionResultSchema = z.object({ regression: regressionSchema });

/**
 * O retrato da execução em segundo plano, só para acompanhá-la: o estado e os eventos dizem quando ela terminou, e o que ela
 * achou vem de `quality.assessment.execution`, que é o registro gravado pelo motor.
 */
export const assessmentRunSnapshotSchema = snapshotOf(z.record(z.string(), z.unknown()));

export type Assessment = z.infer<typeof assessmentSchema>;
export type AssessmentCredentials = z.infer<typeof assessmentCredentialsSchema>;
export type AssessmentView = z.infer<typeof assessmentViewSchema>;
export type AssessmentSummary = z.infer<typeof assessmentSummarySchema>;
export type SurfaceItem = z.infer<typeof surfaceItemSchema>;
export type SurfaceMap = z.infer<typeof surfaceMapSchema>;
export type SurfaceComparison = z.infer<typeof surfaceComparisonSchema>;
export type StoredPlan = z.infer<typeof storedPlanSchema>;
export type PlanDocument = StoredPlan['plan'];
export type AssessmentPlanVersion = z.infer<typeof assessmentPlanVersionSchema>;
export type PlanScenario = z.infer<typeof planScenarioSchema>;
export type PlanStep = z.infer<typeof planStepSchema>;
export type PlanLocator = z.infer<typeof planLocatorSchema>;
export type PlanProposal = z.infer<typeof planProposalSchema>;
export type PlanSubmission = z.infer<typeof planSubmissionSchema>;
export type PlanProblem = z.infer<typeof planProblemSchema>;
export type AssessmentExecution = z.infer<typeof executionSchema>;
export type LiveFrame = z.infer<typeof liveFrameSchema>;
export type EvidenceImage = z.infer<typeof evidenceImageSchema>;
export type EvidenceComment = z.infer<typeof evidenceCommentSchema>;
export type PackagePreview = z.infer<typeof packagePreviewSchema>;
export type PackageResult = z.infer<typeof packageResultSchema>;
export type AssessmentReport = z.infer<typeof assessmentReportSchema>;
export type AssessmentHistory = z.infer<typeof historySchema>;
export type RegressionSuggestion = z.infer<typeof regressionSchema>;
export type ImpactItem = z.infer<typeof impactItemSchema>;
export type AssessmentHistoryItem = z.infer<typeof historyItemSchema>;
export type TrendPoint = z.infer<typeof trendPointSchema>;
export type CoverageItem = z.infer<typeof coverageItemSchema>;
export type HistoryCoverage = z.infer<typeof historyCoverageSchema>;
export type DataTarget = z.infer<typeof dataTargetSchema>;
export type TestDataView = z.infer<typeof dataViewSchema>;
export type StoredDataPlan = z.infer<typeof storedDataPlanSchema>;
export type DataOperation = z.infer<typeof dataOperationSchema>;
export type DataInventory = z.infer<typeof dataInventorySchema>;
export type InventoryEntry = z.infer<typeof inventoryEntrySchema>;
export type TestDataSchema = z.infer<typeof dataSchemaResultSchema>['schema'];
export type DataPlanSubmission = z.infer<typeof dataPlanSubmissionSchema>;
