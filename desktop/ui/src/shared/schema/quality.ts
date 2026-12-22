import { z } from 'zod';

export const reviewSeveritySchema = z.enum(['critical', 'high', 'medium', 'low', 'informational']);

/** O quanto o motor prova: confirmado (o padrão já é o defeito), heurística (depende do contexto) ou hipótese (depende do que está fora do diff). */
export const reviewConfidenceSchema = z.enum(['confirmed', 'heuristic', 'hypothesis']);

export const reviewVerdictSchema = z.enum([
  'approved',
  'approved_with_warnings',
  'rejected',
  'inconclusive',
  'not_run'
]);

export const reviewFindingSchema = z.object({
  id: z.string(),
  ruleId: z.string(),
  reviewId: z.string(),
  projectId: z.string(),
  path: z.string(),
  startLine: z.number().nullable(),
  endLine: z.number().nullable(),
  onChangedLines: z.boolean(),
  category: z.string(),
  severity: reviewSeveritySchema,
  confidence: reviewConfidenceSchema,
  title: z.string(),
  description: z.string(),
  /** O trecho nunca traz o valor de um segredo. */
  evidence: z.object({
    excerpt: z.string(),
    relation: z.string(),
    origin: z.string(),
    symbol: z.string().nullable(),
    contextConsulted: z.array(z.string())
  }),
  expectedBehavior: z.string(),
  actualBehavior: z.string(),
  suggestedCorrection: z.string(),
  relatedRequirement: z.string().nullable(),
  relatedArchitectureRule: z.string().nullable(),
  source: z.string(),
  detector: z.string(),
  status: z.string(),
  createdAt: z.string(),
  /** O que o achado faz com a entrega; ausente nas revisões gravadas antes da Q4. */
  mode: z.enum(['informative', 'warning', 'blocking']).nullish()
});

export const reviewJudgeSchema = z.object({
  id: z.string(),
  name: z.string(),
  verdict: reviewVerdictSchema,
  reason: z.string(),
  criteria: z.array(z.string()),
  findingIds: z.array(z.string()),
  deterministic: z.boolean()
});

export const reviewFileSchema = z.object({
  path: z.string(),
  oldPath: z.string().nullable(),
  status: z.string(),
  added: z.number(),
  removed: z.number(),
  analyzed: z.boolean(),
  skippedReason: z.string().nullable()
});

export const reviewCountsSchema = z.object({
  files: z.number(),
  filesAnalyzed: z.number(),
  findings: z.number(),
  confirmed: z.number(),
  needsCheck: z.number(),
  recommendations: z.number(),
  bySeverity: z.record(z.string(), z.number())
});

export const modelRunSchema = z.object({
  purpose: z.string(),
  state: z.enum(['used', 'failed', 'skipped']),
  model: z.string().nullable(),
  modelVersion: z.string().nullable(),
  promptHash: z.string().nullable(),
  inputTokens: z.number(),
  outputTokens: z.number(),
  accepted: z.number(),
  discarded: z.number(),
  failureCode: z.string().nullable()
});

export const conformanceReportSchema = z.object({
  run: modelRunSchema,
  findings: z.array(
    z.object({
      ruleId: z.string(),
      ruleQuote: z.string(),
      path: z.string(),
      line: z.number(),
      excerpt: z.string(),
      title: z.string(),
      explanation: z.string()
    })
  ),
  rulesSent: z.array(z.string()),
  rulesNotApplicable: z.number(),
  omissions: z.array(z.object({ id: z.string(), title: z.string(), path: z.string().nullable(), reason: z.string() }))
});

export const requirementCheckSchema = z.object({
  index: z.number(),
  text: z.string(),
  status: z.enum(['met', 'partial', 'not_met', 'unknown']),
  path: z.string().nullable(),
  line: z.number().nullable(),
  excerpt: z.string().nullable(),
  note: z.string().nullable()
});

export const gateStateSchema = z.enum(['passed', 'failed', 'blocked', 'not_run', 'timed_out', 'cancelled']);

export const gateResultSchema = z.object({
  id: z.string(),
  kind: z.string(),
  tool: z.string(),
  command: z.string(),
  directory: z.string(),
  origin: z.string(),
  state: gateStateSchema,
  exitCode: z.number().nullable(),
  durationMs: z.number(),
  summary: z.string(),
  logTail: z.string().nullable()
});

export const dependencyScanSchema = z.object({
  state: z.enum(['used', 'nothing', 'failed', 'unavailable']),
  source: z.string(),
  packages: z.number(),
  affected: z.number(),
  advisories: z.number(),
  ecosystems: z.array(z.string()),
  truncated: z.boolean(),
  failureCode: z.string().nullable()
});

/** O item sincronizado de onde a revisão partiu; o motor o relê, então título e tipo são os do Spock, não os da tela. */
export const reviewOriginSchema = z.object({
  provider: z.string(),
  integrationId: z.string(),
  key: z.string(),
  title: z.string(),
  type: z.string(),
  url: z.string(),
  syncedAsOf: z.string().nullable()
});

/** Um ponto cego do mapa: o que ele não enxerga no diff. Um tipo novo do motor chega como texto. */
export const reviewImpactBlindSpotSchema = z.object({
  kind: z.string(),
  detail: z.string(),
  where: z.string().nullable()
});

/**
 * O impacto do diff no mapa do índice, como a revisão o leu: quem depende dos arquivos alterados e ficou fora da alteração, se o mapa mostra um teste direto
 * de cada um, o corte e os pontos cegos. É fato do mapa, nunca entra no veredito. Nulo nas revisões anteriores à versão 3 do contrato.
 */
export const reviewImpactSchema = z.object({
  state: z.enum(['read', 'not_run', 'unavailable']),
  reason: z.string().nullable(),
  seeds: z.number(),
  depth: z.number(),
  graphRevision: z.number().nullable(),
  total: z.number(),
  dependents: z.array(
    z.object({
      path: z.string(),
      kind: z.string(),
      distance: z.number(),
      strength: z.enum(['strong', 'probable', 'possible']),
      route: z.array(z.string()),
      test: z.enum(['direct', 'none', 'not_verifiable'])
    })
  ),
  withoutTest: z.number(),
  withoutTestPaths: z.array(z.string()),
  notVerifiable: z.number(),
  cutOmitted: z.number(),
  blindSpots: z.array(reviewImpactBlindSpotSchema),
  staleChecked: z.boolean(),
  staleFiles: z.array(z.string())
});

/** O que a revisão leu do harness do projeto e do diff, mais o lint do harness quando a pessoa autorizou rodá-lo: só fatos. */
export const projectHarnessReportSchema = z.object({
  detected: z.enum(['configured', 'minimal', 'absent']),
  instructions: z.number(),
  skills: z.number(),
  agents: z.number(),
  rules: z.number(),
  gates: z.array(z.string()),
  specCycle: z.boolean(),
  touched: z.array(z.string()),
  removed: z.array(z.string()),
  specCycleTouched: z.boolean()
});

export const reviewSchema = z.object({
  contract: z.string(),
  id: z.string(),
  projectId: z.string(),
  mode: z.enum(['working_tree', 'branch', 'commit']),
  branch: z.string().nullable(),
  base: z.string().nullable(),
  head: z.string().nullable(),
  headCommit: z.string().nullable(),
  createdAt: z.string(),
  finishedAt: z.string(),
  verdict: reviewVerdictSchema,
  summary: z.string(),
  counts: reviewCountsSchema,
  files: z.array(reviewFileSchema),
  findings: z.array(reviewFindingSchema),
  judges: z.array(reviewJudgeSchema),
  rulesApplied: z.array(z.string()),
  contextConsulted: z.array(z.string()),
  limitations: z.array(z.string()),
  nextActions: z.array(z.string()),
  /** Só existem quando a pessoa pediu o modelo, os critérios ou as verificações; nulos nas revisões antigas. */
  modelRuns: z.array(modelRunSchema).nullish(),
  /** Só existe na revisão por modelo; o texto dele chega pronto em `conformanceLine` da resposta. */
  conformance: conformanceReportSchema.nullish(),
  requirements: z.array(requirementCheckSchema).nullish(),
  gates: z.array(gateResultSchema).nullish(),
  /** Só existe quando a pessoa pediu a consulta de vulnerabilidades das dependências. */
  dependencyScan: dependencyScanSchema.nullish(),
  /** Só existe quando a pessoa partiu de um item sincronizado (Jira, GitHub). */
  origin: reviewOriginSchema.nullish(),
  /** O que a revisão mediu do harness que o projeto já tinha; o texto chega pronto em `harnessFollow` da resposta. */
  projectHarness: projectHarnessReportSchema.nullish(),
  /** Identidade (hash) da pasta de trabalho que a revisão leu; só nas revisões da pasta de trabalho feitas por motor que já registra a identidade. */
  treeId: z.string().nullish(),
  /** Hash só do conteúdo alterado, sem o commit de partida: deixa uma revisão feita antes do commit valer depois dele se o conteúdo não mudou. Nulo nas revisões de commit e nas antigas. */
  contentId: z.string().nullish(),
  /** O impacto do diff no mapa do índice; só nas revisões feitas com a versão 3 do contrato das ferramentas de revisão. */
  impact: reviewImpactSchema.nullish()
});

export const findingDecisionSchema = z.object({
  findingId: z.string(),
  decision: z.enum(['confirmed', 'dismissed_false_positive', 'accepted_risk', 'fix_requested']),
  justification: z.string().nullable(),
  decidedAt: z.string(),
  reviewId: z.string()
});

export const deliveryDecisionSchema = z.object({
  reviewId: z.string(),
  decision: z.enum(['approved', 'rejected']),
  justification: z.string(),
  decidedAt: z.string()
});

/** O veredito do motor não muda com as decisões: elas só dizem o que ainda bloqueia e se a pessoa assinou a entrega. */
export const reviewStatusSchema = z.object({
  engineVerdict: reviewVerdictSchema,
  openBlocking: z.number(),
  openNeedsCheck: z.number(),
  readyForDelivery: z.boolean(),
  delivery: deliveryDecisionSchema.nullable()
});

/** A linha de conformidade com o Harness, já em texto: o motor a monta para a tela, o MCP e a conferência da entrega dizerem o mesmo. */
export const conformanceLineSchema = z.object({
  state: z.enum(['not_checked', 'ran', 'not_run']),
  headline: z.string(),
  details: z.array(z.string()),
  notice: z.string()
});

/** Nunca diz "seguido": o Spock só mede o que leu do disco e do diff. */
export const harnessFollowLineSchema = z.object({
  state: z.enum(['no_harness', 'not_measured', 'not_followed', 'gates_passed']),
  headline: z.string(),
  details: z.array(z.string()),
  notice: z.string()
});

export const reviewResponseSchema = z.object({
  review: reviewSchema,
  decisions: z.array(findingDecisionSchema),
  status: reviewStatusSchema,
  conformanceLine: conformanceLineSchema,
  harnessFollow: harnessFollowLineSchema
});

export const gateCandidateSchema = z.object({
  id: z.string(),
  kind: z.string(),
  tool: z.string(),
  command: z.string(),
  directory: z.string(),
  origin: z.string()
});

export const checkStatusSchema = gateCandidateSchema.extend({
  /** authorized: a pessoa autorizou este comando; changed: o script mudou depois da autorização; none: nunca autorizada. */
  authorization: z.enum(['authorized', 'changed', 'none']),
  authorizedAt: z.string().nullable(),
  lastRun: z
    .object({
      state: z.string(),
      exitCode: z.number().nullable(),
      durationMs: z.number(),
      summary: z.string(),
      ranAt: z.string(),
      client: z.string().nullable()
    })
    .nullable()
});

export type CheckStatus = z.infer<typeof checkStatusSchema>;

export const checksListSchema = z.object({ checks: z.array(checkStatusSchema), runLimit: z.number() });

export const gatesListSchema = z.object({ gates: z.array(gateCandidateSchema), modelAvailable: z.boolean() });

export const reviewItemSummarySchema = z.object({
  integrationId: z.string(),
  provider: z.string(),
  providerName: z.string(),
  source: z.string(),
  key: z.string(),
  title: z.string(),
  type: z.string(),
  status: z.string(),
  statusCategory: z.string(),
  url: z.string(),
  hasDescription: z.boolean(),
  hasCriteria: z.boolean()
});

export const reviewItemListSchema = z.object({
  result: z.object({
    items: z.array(reviewItemSummarySchema),
    total: z.number(),
    asOf: z.string().nullable()
  })
});

export const reviewItemCriteriaSchema = z.object({
  result: z.object({
    origin: reviewOriginSchema,
    criteria: z.array(z.string()),
    /** Como os critérios foram achados no texto: sempre inferido, nunca um campo do provedor. */
    method: z.enum(['section', 'gherkin', 'none']),
    truncated: z.boolean(),
    note: z.string().nullable(),
    /** Falso quando a última sincronização da fonte não terminou: o item pode ter mudado desde `syncedAsOf`. */
    complete: z.boolean()
  })
});

export const correctionBriefSchema = z.object({
  brief: z.object({
    reviewId: z.string(),
    attempt: z.number(),
    maxAttempts: z.number(),
    stopped: z.boolean(),
    items: z.array(z.object({ findingId: z.string(), title: z.string(), location: z.string(), attempt: z.number() })),
    constraints: z.array(z.string()),
    text: z.string()
  })
});

export const reviewSummarySchema = z.object({
  id: z.string(),
  mode: z.enum(['working_tree', 'branch', 'commit']),
  branch: z.string().nullable(),
  base: z.string().nullable(),
  head: z.string().nullable(),
  createdAt: z.string(),
  verdict: reviewVerdictSchema,
  summary: z.string(),
  counts: reviewCountsSchema
});

export const reviewListSchema = z.object({ reviews: z.array(reviewSummarySchema) });

export type ReviewFinding = z.infer<typeof reviewFindingSchema>;
export type Review = z.infer<typeof reviewSchema>;
export type ReviewSummary = z.infer<typeof reviewSummarySchema>;
export type ReviewVerdict = z.infer<typeof reviewVerdictSchema>;
export type ReviewView = z.infer<typeof reviewResponseSchema>;
export type FindingDecision = z.infer<typeof findingDecisionSchema>;
export type GateResult = z.infer<typeof gateResultSchema>;
export type CorrectionBrief = z.infer<typeof correctionBriefSchema>['brief'];
