import { z } from 'zod';

import { snapshotOf } from './run';

export const IDEA_STAGES = ['specification', 'architecture', 'backlog'] as const;
export type IdeaStage = (typeof IDEA_STAGES)[number];

export const ideaCheckSchema = z.object({
  id: z.string(),
  label: z.string(),
  passed: z.boolean(),
  detail: z.string().nullable()
});

/** O que o modelo escreveu para a etapa e o que o motor conferiu. `artifact` volta inteiro para a etapa seguinte. */
export const ideaDraftSchema = z.object({
  stage: z.enum(IDEA_STAGES),
  artifact: z.record(z.string(), z.unknown()).nullable(),
  checks: z.array(ideaCheckSchema),
  valid: z.boolean(),
  attempts: z.number(),
  inputTokens: z.number(),
  outputTokens: z.number()
});

export const SCOPE_CREATE = ['frontend', 'backend', 'both'] as const;
export const SCOPE_API_KINDS = ['local', 'repository', 'openapi'] as const;
export const SCOPE_WHERE = ['local', 'existing-remote', 'new-remote'] as const;
export const SCOPE_AUTH_KINDS = ['api-key-header', 'session-cookie', 'none'] as const;
export const SCOPE_LAYOUTS = ['dedicated', 'monorepo'] as const;

/** O escopo que a pessoa decide antes da especificação: o que o Spock cria, o sistema existente e onde o código vive. */
export const projectScopeSchema = z.object({
  create: z.enum(SCOPE_CREATE),
  existingApi: z
    .object({
      kind: z.enum(SCOPE_API_KINDS),
      location: z.string(),
      summary: z.string().nullish(),
      /** Como o contrato do sistema existente autentica; sem ele o esqueleto não cria renovação de sessão. */
      auth: z.object({ kind: z.enum(SCOPE_AUTH_KINDS), header: z.string().nullish() }).nullish()
    })
    .nullish(),
  repository: z
    .object({ where: z.enum(SCOPE_WHERE), url: z.string().nullish(), layout: z.enum(SCOPE_LAYOUTS).nullish() })
    .nullish(),
  visualReference: z.string().nullish()
});

/** Modo Sessão: o arquivo que o agente da pessoa gravou, conferido etapa por etapa pelo motor. */
export const projectDesignSchema = z.object({
  design: z.object({
    path: z.string(),
    found: z.boolean(),
    idea: z.string().nullable(),
    checks: z.array(ideaCheckSchema),
    stages: z.array(
      z.object({
        stage: z.enum(IDEA_STAGES),
        artifact: z.record(z.string(), z.unknown()).nullable(),
        checks: z.array(ideaCheckSchema),
        valid: z.boolean()
      })
    ),
    valid: z.boolean(),
    scope: projectScopeSchema.nullish()
  })
});

const scaffoldStepSchema = z.object({
  id: z.string(),
  part: z.string(),
  title: z.string(),
  directory: z.string(),
  command: z.string().nullable(),
  file: z.string().nullable(),
  content: z.string().nullable()
});

/** O plano de criação do esqueleto (versões da política e comandos oficiais) e o que o motor conferiu nos arquivos. */
export const projectScaffoldSchema = z.object({
  scaffold: z.object({
    plan: z.object({
      supported: z.boolean(),
      problems: z.array(z.string()),
      notes: z.array(z.string()),
      projectName: z.string(),
      backend: z.boolean(),
      frontend: z.boolean(),
      technologies: z.array(
        z.object({
          id: z.string(),
          name: z.string(),
          cycle: z.string(),
          version: z.string(),
          channel: z.string(),
          eol: z.string().nullable(),
          language: z.string().nullable(),
          reason: z.string(),
          source: z.string().nullable(),
          checkedAt: z.string().nullable()
        })
      ),
      steps: z.array(scaffoldStepSchema),
      verification: z.array(scaffoldStepSchema),
      recordPath: z.string(),
      record: z.string().nullable(),
      scope: projectScopeSchema.nullish(),
      /** Onde o frontend nasce: "frontend", ou "." quando ele é o repositório inteiro. */
      frontendDirectory: z.string()
    }),
    checks: z.array(
      z.object({
        id: z.string(),
        part: z.string(),
        label: z.string(),
        passed: z.boolean(),
        detail: z.string().nullable()
      })
    ),
    done: z.boolean()
  })
});

export const ideaPlanSchema = z.object({
  planId: z.string(),
  projectId: z.string(),
  changes: z.array(
    z.object({
      path: z.string(),
      op: z.string(),
      diff: z.string(),
      truncated: z.boolean(),
      beforeHash: z.string().nullable(),
      afterHash: z.string()
    })
  )
});

export const ideaSaveResultSchema = z.object({
  runId: z.string(),
  kind: z.literal('idea'),
  outcome: z.string(),
  files: z.array(z.object({ path: z.string(), op: z.string(), status: z.string() })),
  error: z.string().nullable()
});

export const ideaSaveSnapshotSchema = snapshotOf(ideaSaveResultSchema);

const text = z.string().catch('');
const texts = z.array(z.string()).catch([]);

/** Leitura tolerante só para mostrar: quem decide se a etapa vale é o motor, pelas verificações. */
export const ideaSpecificationView = z.object({
  title: text,
  problem: text,
  users: texts,
  goals: texts,
  requirements: z.array(z.object({ id: text, text, priority: text })).catch([]),
  nonFunctional: z.array(z.object({ id: text, text })).catch([]),
  outOfScope: texts,
  openQuestions: texts
});

const flag = z.boolean().catch(false);
const count = z.number().catch(0);
const optionalText = z.string().nullable().optional().catch(null);

/** A estrutura de pastas do código decidida com o formato (campo `codeStructure` da análise): só para conferir antes de aprovar. */
export const codeStructureView = z.object({
  origin: text,
  style: text,
  framework: text,
  reason: text,
  featuresFolder: text,
  features: z
    .array(
      z.object({
        domain: text,
        path: text,
        servicePath: text,
        screens: z.array(z.object({ resource: text, path: text })).catch([])
      })
    )
    .catch([]),
  serviceFiles: texts,
  sharedFolders: texts,
  architectureTest: text
});

/**
 * A análise do formato da interface que o motor calcula sozinha e põe na arquitetura e no backlog (campo derivado `interfaceAnalysis`):
 * leitura tolerante só para mostrar. A decisão não volta pela tela: o motor refaz a análise e a corrige só pelo `interfaceLayout` com motivo.
 */
export const interfaceAnalysisView = z.object({
  origin: text,
  kind: text,
  kindReason: text,
  navigation: z
    .object({
      kind: text,
      collapsible: flag,
      grouped: flag,
      breadcrumb: flag,
      mobileDrawer: flag,
      reason: text,
      areas: z.array(z.object({ name: text, submenu: flag, items: texts })).catch([])
    })
    .catch({
      kind: '',
      collapsible: false,
      grouped: false,
      breadcrumb: false,
      mobileDrawer: false,
      reason: '',
      areas: []
    }),
  resources: z
    .array(
      z.object({
        name: text,
        label: optionalText,
        route: text,
        area: optionalText,
        list: text,
        filterForm: text,
        paginated: flag,
        filtersInUrl: flag,
        create: optionalText,
        edit: optionalText,
        detail: optionalText,
        confirmDelete: flag,
        assumed: flag,
        reason: text,
        actions: count,
        confirmActions: count,
        workspace: flag
      })
    )
    .catch([]),
  signals: z
    .object({
      resources: count,
      areas: count,
      destinations: count,
      crudResources: count,
      authenticated: flag,
      publicContent: flag,
      contractRead: flag
    })
    .catch({
      resources: 0,
      areas: 0,
      destinations: 0,
      crudResources: 0,
      authenticated: false,
      publicContent: false,
      contractRead: false
    }),
  questions: z.array(z.object({ id: text, text, assumption: text })).catch([]),
  divergences: texts,
  codeStructure: codeStructureView.optional().catch(undefined)
});

const themeColorsView = z.object({ primary: text, background: text });

export const themeProposalView = z.object({
  id: text,
  name: text,
  summary: text,
  radius: z.number().catch(0),
  density: text,
  light: themeColorsView,
  dark: themeColorsView
});

export const ideaArchitectureView = z.object({
  interfaceAnalysis: interfaceAnalysisView.optional().catch(undefined),
  themeProposals: z.array(themeProposalView).optional().catch(undefined),
  savedTheme: z
    .object({ proposal: text, mode: text, density: text, brand: z.string().nullish() })
    .optional()
    .catch(undefined),
  style: text,
  summary: text,
  components: z.array(z.object({ id: text, name: text, responsibility: text, requirements: texts })).catch([]),
  factors: z.array(z.object({ id: text, criterion: text, fact: text, favors: text })).catch([]),
  stack: z
    .array(
      z.object({
        area: text,
        choice: text,
        reason: text,
        question: text,
        option: text,
        factors: texts,
        requirements: texts,
        alternatives: z.array(z.object({ choice: text, whyNot: text })).catch([]),
        tradeoffs: text,
        exception: text
      })
    )
    .catch([]),
  risks: z.array(z.object({ text, mitigation: text })).catch([]),
  decisions: z.array(z.object({ title: text, choice: text, reason: text })).catch([])
});

export const ideaBacklogView = z.object({
  interfaceAnalysis: interfaceAnalysisView.optional().catch(undefined),
  epics: z
    .array(
      z.object({
        id: text,
        title: text,
        stories: z
          .array(z.object({ id: text, title: text, requirements: texts, acceptance: texts, estimate: text }))
          .catch([])
      })
    )
    .catch([])
});

export type ProjectScope = z.infer<typeof projectScopeSchema>;
export type IdeaDraft = z.infer<typeof ideaDraftSchema>;
export type IdeaPlan = z.infer<typeof ideaPlanSchema>;
export type ProjectDesign = z.infer<typeof projectDesignSchema>['design'];
export type ProjectScaffold = z.infer<typeof projectScaffoldSchema>['scaffold'];
export type IdeaSaveResult = z.infer<typeof ideaSaveResultSchema>;
export type IdeaArtifact = Record<string, unknown>;
export type InterfaceAnalysis = z.infer<typeof interfaceAnalysisView>;
export type ThemeProposalView = z.infer<typeof themeProposalView>;
export type CodeStructureView = z.infer<typeof codeStructureView>;
