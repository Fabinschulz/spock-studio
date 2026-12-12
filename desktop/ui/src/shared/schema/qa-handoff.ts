import { z } from 'zod';

import { assessmentCheckSchema, planStepSchema } from './quality-assessment';

// A passagem da tarefa implementada para o QA (`quality.handoff.*`): o que mudou na worktree, que telas isso toca, o que vale testar e o que o
// ambiente precisa. Tudo é leitura (git, arquivos de modelo, texto do ticket); os textos vêm prontos do motor. Nenhum valor de variável
// de ambiente passa por aqui: só os nomes.

/** De onde saiu cada cenário: nunca de modelo. `route_smoke` é o único que o motor sabe executar sem texto da pessoa. */
export const handoffOriginSchema = z.enum(['ticket_criterion', 'brief_criterion', 'route_smoke']);
export type HandoffOrigin = z.infer<typeof handoffOriginSchema>;

/** `not_verified`: não deu para provar sem instalar ou iniciar algo. Nunca vira `ok`. */
export const checklistStatusSchema = z.enum(['ok', 'missing', 'not_verified', 'not_applicable']);
export type ChecklistStatus = z.infer<typeof checklistStatusSchema>;

export const handoffFileSchema = z.object({ path: z.string(), status: z.string(), frontend: z.boolean() });

export const handoffChangeSchema = z.object({
  branch: z.string(),
  base: z.string(),
  baseCommit: z.string().nullable(),
  head: z.string().nullable(),
  changedFiles: z.number(),
  truncated: z.boolean(),
  /** A worktree tem alteração sem commit: só o commitado entra no diff. */
  uncommittedChanges: z.boolean(),
  files: z.array(handoffFileSchema)
});

export const handoffFrontendSchema = z.object({
  present: z.boolean(),
  changed: z.boolean(),
  frameworks: z.array(z.string()),
  reason: z.string()
});

export const handoffRouteMapSchema = z.object({
  available: z.boolean(),
  /** Por que não há mapa, quando não há: o motor não inventa telas. */
  reason: z.string().nullable(),
  pages: z.number(),
  endpoints: z.number(),
  lineAccurate: z.boolean()
});

export const handoffScreenSchema = z.object({
  path: z.string(),
  kind: z.string(),
  /** `direct`: a declaração da tela ou o componente dela mudou; `related`: o arquivo comum mudou. */
  reason: z.string(),
  file: z.string(),
  line: z.number(),
  /** O caminho tem parâmetro (/pedidos/:id): abri-lo pede escolher um registro. */
  param: z.boolean()
});

export const handoffEndpointSchema = z.object({
  method: z.string(),
  path: z.string(),
  reason: z.string(),
  file: z.string()
});

/** Um agrupamento das telas pelo primeiro trecho do caminho: contagem de rota, não conhecimento do fluxo de negócio. */
export const handoffJourneySchema = z.object({ id: z.string(), title: z.string(), screens: z.array(z.string()) });

export const handoffScenarioSchema = z.object({
  id: z.string(),
  title: z.string(),
  origin: handoffOriginSchema,
  /** O critério como estava escrito (ticket ou pedido); nulo no cenário de rota. */
  source: z.string().nullable(),
  path: z.string().nullable(),
  executable: z.boolean()
});

export const handoffEnvironmentAdviceSchema = z.object({
  recommended: z.enum(['local', 'development', 'staging']),
  reason: z.string(),
  alternatives: z.array(z.string()),
  baseUrlHint: z.string().nullable(),
  baseUrlBasis: z.string().nullable()
});

export const handoffVariableSchema = z.object({
  name: z.string(),
  /** Parece segredo pelo nome (token, secret, key, password): a tela nunca mostra nem pede o valor em texto aberto. */
  secret: z.boolean(),
  needsValue: z.boolean(),
  sources: z.array(z.string())
});

export const handoffCredentialNeedSchema = z.object({ kind: z.string(), reason: z.string() });
export const handoffDataNeedSchema = z.object({ description: z.string(), basis: z.string() });

export const checklistItemSchema = z.object({
  id: z.string(),
  label: z.string(),
  status: checklistStatusSchema,
  detail: z.string().nullable(),
  fix: z.string().nullable()
});

export const environmentReadinessSchema = z.object({
  worktreeExists: z.boolean(),
  /** Nenhum item essencial está ausente. Não prova que a aplicação sobe: o Spock não a inicia. */
  canStart: z.boolean(),
  checklist: z.array(checklistItemSchema),
  missing: z.array(z.string()),
  startCommands: z.array(
    z.object({ source: z.string(), name: z.string(), command: z.string(), port: z.number().nullable() })
  ),
  services: z.array(z.object({ name: z.string(), kind: z.string(), source: z.string(), port: z.number().nullable() })),
  ports: z.array(z.number()),
  limitations: z.array(z.string())
});
export type EnvironmentReadiness = z.infer<typeof environmentReadinessSchema>;

/** O rascunho do plano de testes: o mesmo contrato do plano da avaliação, que a pessoa revisa e aprova pelo hash. O motor omite o que não existe. */
export const handoffDraftPlanSchema = z.object({
  contract: z.string(),
  scenarios: z.array(
    z.object({
      id: z.string(),
      title: z.string(),
      steps: z.array(planStepSchema),
      writes: z.array(z.object({ method: z.string(), path: z.string() })).nullish()
    })
  )
});
export type HandoffDraftPlan = z.infer<typeof handoffDraftPlanSchema>;

export const qaHandoffSchema = z.object({
  contract: z.string(),
  projectId: z.string(),
  taskId: z.string().nullable(),
  key: z.string().nullable(),
  createdAt: z.string(),
  /** A mudança toca interface: é isto que decide se a tarefa pede validação de tela. */
  involvesFrontend: z.boolean(),
  change: handoffChangeSchema,
  frontend: handoffFrontendSchema,
  stacks: z.array(z.string()),
  routeMap: handoffRouteMapSchema,
  screens: z.array(handoffScreenSchema),
  endpoints: z.array(handoffEndpointSchema),
  journeys: z.array(handoffJourneySchema),
  scenarios: z.array(handoffScenarioSchema),
  environment: handoffEnvironmentAdviceSchema,
  variables: z.array(handoffVariableSchema),
  credentials: z.array(handoffCredentialNeedSchema),
  data: z.array(handoffDataNeedSchema),
  readiness: environmentReadinessSchema,
  draftPlan: handoffDraftPlanSchema.nullable(),
  limitations: z.array(z.string()),
  /** SHA-256 do conteúdo (sem a hora): o mesmo conteúdo dá o mesmo hash. */
  hash: z.string()
});
export type QaHandoff = z.infer<typeof qaHandoffSchema>;
export type HandoffScenario = z.infer<typeof handoffScenarioSchema>;
export type HandoffScreen = z.infer<typeof handoffScreenSchema>;
export type HandoffVariable = z.infer<typeof handoffVariableSchema>;

export const handoffRegistrationSchema = z.object({ taskId: z.string(), artifactId: z.string(), changed: z.boolean() });

/** `registered` é nulo quando não havia tarefa do ciclo ligada à branch; `notRegisteredReason` diz por quê. */
export const handoffPrepareResultSchema = z.object({
  handoff: qaHandoffSchema,
  registered: handoffRegistrationSchema.nullable(),
  notRegisteredReason: z.string().nullable()
});
export type HandoffPrepareResult = z.infer<typeof handoffPrepareResultSchema>;

/** `handoff` é nulo se ainda não foi preparado. */
export const handoffGetResultSchema = z.object({ handoff: qaHandoffSchema.nullable() });

export const handoffRemoteCheckSchema = z.object({
  kind: z.string(),
  baseUrl: z.string(),
  /** Passou pela política do QA: produção, rede interna sem autorização e origem fora da lista são recusadas antes de qualquer conexão. */
  allowed: z.boolean(),
  code: z.string().nullable(),
  message: z.string().nullable(),
  check: assessmentCheckSchema.nullable()
});

export const handoffEnvironmentResultSchema = z.object({
  environment: z.object({ local: environmentReadinessSchema, remote: handoffRemoteCheckSchema.nullable() })
});
export type HandoffEnvironmentResult = z.infer<typeof handoffEnvironmentResultSchema>;

export const handoffReportLinkSchema = z.object({
  taskId: z.string(),
  artifactId: z.string(),
  /** O hash do relatório: o texto fica na avaliação, nunca na tarefa. */
  hash: z.string(),
  assessmentId: z.string(),
  runId: z.string(),
  pullRequest: z.number().nullable(),
  changed: z.boolean()
});
export type HandoffReportLink = z.infer<typeof handoffReportLinkSchema>;
export const handoffReportResultSchema = z.object({ link: handoffReportLinkSchema });
