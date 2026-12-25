import { z } from 'zod';

import { blindSpotSchema, pathStrengthSchema } from './workflow';

/** Categoria e cobertura do Harness vêm prontas do motor. */
export const technologyProfileSchema = z.object({
  projectId: z.string(),
  analyzedAt: z.string(),
  technologies: z.array(
    z.object({
      id: z.string(),
      name: z.string(),
      category: z.string(),
      versions: z.array(z.string()),
      roots: z.array(z.string()),
      confidence: z.enum(['high', 'medium', 'low']),
      evidence: z.array(z.string())
    })
  ),
  tooling: z.array(z.object({ kind: z.string(), name: z.string(), command: z.string().nullable() })),
  aiEnvironments: z.array(z.string()),
  connections: z.array(z.object({ role: z.string(), provider: z.string(), resource: z.string() })),
  harness: z.array(
    z.object({ technology: z.string(), ruleId: z.string().nullable(), covered: z.boolean(), detail: z.string() })
  ),
  history: z.array(
    z.object({
      at: z.string(),
      kind: z.enum(['created', 'added', 'removed', 'changed']),
      subject: z.string(),
      from: z.string().nullable(),
      to: z.string().nullable()
    })
  )
});

/** Situação de suporte de cada pasta, calculada pelo motor a partir do catálogo de versões embutido. */
export const compatibilitySchema = z.object({
  catalogGeneratedAt: z.string(),
  catalogStale: z.boolean(),
  modules: z.array(
    z.object({
      root: z.string(),
      technologyId: z.string(),
      name: z.string(),
      version: z.string().nullable(),
      origin: z.enum(['stack', 'runtime', 'framework']),
      status: z.enum([
        'current',
        'supported',
        'maintenance',
        'end-of-life',
        'preview',
        'partial',
        'unknown',
        'incompatible'
      ]),
      statusLabel: z.string(),
      eol: z.string().nullable(),
      newestStable: z.string().nullable(),
      confirmed: z.boolean(),
      reason: z.string()
    })
  )
});

export const profileResultSchema = z.object({
  profile: technologyProfileSchema.nullable(),
  compatibility: compatibilitySchema.nullable().optional()
});

export type TechnologyProfile = z.infer<typeof technologyProfileSchema>;
export type Compatibility = z.infer<typeof compatibilitySchema>;
export type ProfileResult = z.infer<typeof profileResultSchema>;
export type ProfileChange = TechnologyProfile['history'][number];

/** Sem `authorized`, nada vai e `documents` é zero. Só contagens e rótulos: o texto dos itens não sai do motor. */
export const knowledgeExternalSourceSchema = z.object({
  integrationId: z.string(),
  providerName: z.string(),
  resourceName: z.string(),
  authorized: z.boolean(),
  dataKinds: z.array(z.string()),
  items: z.number(),
  documents: z.number(),
  /** Itens autorizados que ficaram de fora: acima do limite ou com possível segredo no texto. */
  withheld: z.number(),
  indexed: z.number(),
  pending: z.number(),
  outdated: z.number()
});

/** Só contagens: o texto das decisões não sai do motor por esta resposta. */
export const knowledgeMemorySchema = z.object({
  documents: z.number(),
  indexed: z.number(),
  pending: z.number(),
  outdated: z.number()
});

/**
 * A última vez que o motor conferiu as fontes contra o índice. `partial`: sobrou fonte mudada fora do índice. `running`: a
 * atualização não terminou no tempo de espera e continua em segundo plano; as contagens são as daquela hora.
 */
export const knowledgeRefreshSchema = z.object({
  projectId: z.string(),
  outcome: z.enum(['upToDate', 'updated', 'partial', 'running']),
  refreshedAt: z.string(),
  sources: z.number(),
  updated: z.number(),
  removed: z.number(),
  pending: z.number(),
  documents: z.number(),
  chunks: z.number(),
  /** Documentos que bateram no teto de trechos e perderam o fim. */
  truncated: z.number(),
  valid: z.boolean()
});

/**
 * A atualização em andamento, lida sem reler o projeto. `progress` é nulo quando nada está rodando; em `reading` o motor
 * ainda lê os arquivos e as contagens vêm em zero. `pending` são as fontes cuja versão atual ainda não está no índice.
 */
export const knowledgeRefreshStatusSchema = z.object({
  projectId: z.string(),
  progress: z
    .object({
      startedAt: z.string(),
      stage: z.enum(['reading', 'writing']),
      sources: z.number(),
      written: z.number(),
      pending: z.number()
    })
    .nullable(),
  last: knowledgeRefreshSchema.nullable()
});

/**
 * As contagens do mapa estrutural e do histórico que o índice guarda. `unavailable`: a inteligência local não está ligada e a tela
 * não a liga só para contar; `notIndexed`: ligada, mas o projeto ainda não tem índice.
 */
export const knowledgeMapSchema = z.object({
  projectId: z.string(),
  state: z.enum(['read', 'unavailable', 'notIndexed']),
  files: z.number(),
  relations: z.object({ imports: z.number(), uses: z.number(), tests: z.number() }),
  /** Linguagens de código que o índice guarda e nenhum extrator liga: o mapa não vê as relações delas. */
  unmapped: z.array(z.object({ language: z.string(), files: z.number() })),
  /** Arquivos com dependentes demais: o índice mostra só os primeiros `dependentsLimit`. */
  dependentsCut: z.number(),
  dependentsLimit: z.number(),
  /** Arquivos que passaram do teto de arestas do extrator: o índice guarda só as primeiras de cada um. */
  edgesCut: z.number().optional(),
  /** Quantas arestas esse corte tirou, somando os arquivos. */
  edgesDropped: z.number().optional(),
  /** Relações cuja chave leva a mais de um arquivo: o mapa as mostra, mas não sabe qual é a verdadeira. */
  ambiguous: z.number().optional(),
  links: z.object({ changes: z.number(), violates: z.number(), anchors: z.number(), includes: z.number() }),
  runs: z.number(),
  reviews: z.number(),
  releases: z.number(),
  history: z.object({
    commits: z.number(),
    touches: z.number(),
    /** Até que commit o histórico do git está no índice (os dez primeiros caracteres). */
    head: z.string().nullable(),
    readAt: z.string().nullable()
  })
});

/** A evidência que o índice guarda por módulo ou por arquivo: quantos commits, violações, execuções ou revisões e pull requests apontam para ele. */
const mapEvidenceShape = {
  commits: z.number(),
  violations: z.number(),
  anchored: z.number(),
  pullRequests: z.number()
};

/**
 * O mapa que a cena do conhecimento lê, em dois níveis (`engineering.knowledge.graph`). Sem `module` no pedido, `overview` traz os módulos e o que
 * liga um ao outro; com ele, `module` traz os arquivos e as relações. O outro vem nulo. Só caminhos e contagens: o conteúdo dos arquivos não sai do motor.
 */
export const knowledgeGraphSchema = z.object({
  projectId: z.string(),
  state: z.enum(['read', 'unavailable', 'notIndexed']),
  overview: z
    .object({
      modules: z.array(
        z.object({
          /** A pasta de primeiro nível como o índice a guarda (`src/Loja`); `.` são os arquivos da raiz. */
          id: z.string(),
          files: z.number(),
          /** Arquivos de linguagem de código que nenhum extrator liga: o mapa não vê as relações deles. */
          unmapped: z.number(),
          /** Relações entre arquivos do próprio módulo. */
          internal: z.number(),
          indexedAt: z.string().nullable(),
          /** Arquivos do módulo cujas arestas o extrator cortou. */
          edgesCut: z.number().optional(),
          ...mapEvidenceShape
        })
      ),
      /** Quantos pares de arquivos ligam um módulo ao outro, por tipo de relação (`imports`, `uses`, `tests`); `ambiguous` conta os que têm mais de um destino possível. */
      links: z.array(
        z.object({
          source: z.string(),
          target: z.string(),
          kind: z.string(),
          count: z.number(),
          ambiguous: z.number().optional()
        })
      ),
      linksCut: z.number()
    })
    .nullable(),
  module: z
    .object({
      module: z.string(),
      /** Quantos arquivos o módulo tem; `files` traz só os de maior grau quando `truncated`. */
      members: z.number(),
      truncated: z.boolean(),
      files: z.array(
        z.object({
          path: z.string(),
          language: z.string(),
          indexedAt: z.string().nullable(),
          /** Relações do arquivo dentro do módulo e para fora dele. */
          degree: z.number(),
          test: z.boolean(),
          unmapped: z.boolean(),
          /** Quantas arestas o teto do extrator tirou deste arquivo; zero é "nada cortado". */
          edgesDropped: z.number().optional(),
          ...mapEvidenceShape
        })
      ),
      links: z.array(
        z.object({
          source: z.string(),
          target: z.string(),
          kind: z.string(),
          /** A classe de confiança que o índice gravou (`extracted`, `inferred`, `declared`) ou `ambiguous`, quando a chave leva a mais de um arquivo. */
          confidence: z.string().optional(),
          /** Só em `ambiguous`: os arquivos que a chave alcança (até 5); `candidatesTotal` é quantos são. */
          candidates: z.array(z.string()).optional(),
          candidatesTotal: z.number().optional()
        })
      ),
      /** O outro lado de uma relação que sai do módulo: `out` o arquivo depende de `module`, `in` `module` depende do arquivo. */
      external: z.array(
        z.object({ file: z.string(), module: z.string(), kind: z.string(), direction: z.string(), count: z.number() })
      )
    })
    .nullable()
});
const seriesMonthShape = { month: z.string().regex(/^\d{4}-\d{2}$/), commits: z.number() };

/**
 * Commits por mês do projeto e dos módulos mais ativos (`engineering.knowledge.series`), lidos do índice. Só contagens: nenhum sha, mensagem,
 * autor ou arquivo. A lista traz só os meses com commit; a tela completa o eixo com zero. `atCeiling`: o índice tem exatamente o teto da leitura do
 * git, então pode haver commits mais antigos que ele não guarda. `undated`: commits sem data, fora dos meses.
 */
export const knowledgeSeriesSchema = z.object({
  projectId: z.string(),
  state: z.enum(['read', 'unavailable', 'notIndexed']),
  granularity: z.literal('month'),
  from: z.string().nullable(),
  to: z.string().nullable(),
  commits: z.number(),
  undated: z.number(),
  atCeiling: z.boolean(),
  project: z.array(z.object(seriesMonthShape)),
  modules: z.array(
    z.object({
      /** O módulo como no mapa (`src/Loja`); `.` são os arquivos da raiz. */
      id: z.string(),
      total: z.number(),
      months: z.array(z.object(seriesMonthShape))
    })
  ),
  /** Módulos com commit que ficaram fora de `modules` por passar do limite. */
  modulesCut: z.number()
});
/** Um arquivo alcançado pela travessia: a rota até ele, onde o extrator viu cada relação e a faixa do caminho (nunca uma probabilidade). */
const reachItemSchema = z.object({
  path: z.string(),
  /** A relação do último salto; `tests` é um teste que alcança o arquivo. */
  kind: z.enum(['imports', 'uses', 'tests']),
  /** Até 3 linhas do arquivo no disco de agora: num dependente direto, onde o nome aparece; num transitivo, onde o extrator viu a relação. Vazio quando o arquivo mudou depois da indexação. */
  lines: z.array(z.object({ line: z.number(), text: z.string() })),
  way: z.object({
    /** Quantos saltos separam o arquivo do pedido (1 é dependente direto). */
    distance: z.number().int().min(1),
    strength: pathStrengthSchema,
    /** A menor classe de confiança do caminho, como o índice a guarda; um valor novo do motor chega como texto. */
    pathConfidence: z.string(),
    /** Do arquivo pedido até este, passando pelos arquivos do caminho (as duas pontas incluídas). */
    route: z.array(z.string()),
    /** Onde o extrator viu cada relação do caminho: o arquivo e as linhas, nunca o trecho. */
    evidence: z.array(z.object({ file: z.string(), startLine: z.number(), endLine: z.number() })),
    /** Só quando a chave é ambígua (`possible`): os arquivos a que ela pode levar; a travessia não segue por ela. */
    candidates: z.array(z.string()),
    candidatesTotal: z.number()
  })
});

/**
 * O impacto de um arquivo do mapa (`engineering.knowledge.reach`): quem depende dele, até a profundidade pedida, com a distância, a força, a rota
 * e a evidência de cada um, os testes alcançados, o que os tetos cortaram, o que mudou depois da indexação e os pontos cegos. É a travessia da
 * `spock_impact`. Nenhum campo é probabilidade, e `blindSpots` nunca vem vazio: uma resposta sem ponto cego pareceria uma garantia que o mapa não dá.
 * `report` vem nulo quando o `state` não é `read`.
 */
export const knowledgeReachSchema = z.object({
  projectId: z.string(),
  state: z.enum(['read', 'unavailable', 'notIndexed']),
  report: z
    .object({
      /** `file` (o arquivo pedido), `symbol` (um nome de código) ou `none` (nada no índice responde ao pedido). */
      mode: z.enum(['file', 'symbol', 'none']),
      indexed: z.boolean(),
      /** Do mais perto ao mais longe e, em cada distância, do mais firme ao mais fraco; no máximo 30. */
      dependents: z.array(reachItemSchema),
      /** Quantos dependentes a análise achou, antes do limite de `dependents`. */
      total: z.number(),
      /** Arquivos que o mapa liga e que saíram das regras de conhecimento de agora ou não existem mais. */
      withheld: z.number(),
      limitations: z.array(z.string()),
      reach: z.object({
        /** A profundidade que a travessia usou. */
        depth: z.number(),
        graphRevision: z.number().nullable(),
        /** Os testes que a travessia alcançou, do mais perto e firme ao mais longe e fraco. */
        tests: z.array(reachItemSchema),
        testsTotal: z.number(),
        /** O que os tetos da travessia tiraram: `omitted` é a soma, e zero é "nada cortado". */
        cut: z.object({
          byDepth: z.array(z.object({ depth: z.number(), omitted: z.number() })),
          byTotal: z.number(),
          omitted: z.number()
        }),
        /** `checked` falso é "o disco não foi conferido", não "nada mudou"; `files` mudaram depois da indexação. */
        stale: z.object({ checked: z.boolean(), files: z.array(z.string()) }),
        blindSpots: z.array(blindSpotSchema).min(1)
      })
    })
    .nullable()
});

/**
 * A busca por conteúdo do mapa (`engineering.knowledge.search`): os melhores trechos do índice que casam com o texto, até dez. Só caminho, linha e título do
 * trecho; o corpo não sai do motor. `withheld` conta o que casou e ficou de fora por o arquivo ter saído das regras de conhecimento ou não existir mais.
 * Com `areas` no pedido, o motor filtra antes do corte dos dez (cada área recebe os melhores dela) e responde também `counts`.
 */
export const knowledgeSearchSchema = z.object({
  projectId: z.string(),
  state: z.enum(['read', 'unavailable', 'notIndexed']),
  found: z.number(),
  withheld: z.number(),
  hits: z.array(
    z.object({
      path: z.string(),
      startLine: z.number(),
      heading: z.string(),
      /** O arquivo mudou depois da indexação: o trecho pode já não existir como está. */
      stale: z.boolean(),
      /** A área de onde o trecho vem: `file` (arquivo do projeto), `decision`, `knowledge`, `shared`, `reference`, `analysis`, `activity` ou `work`. */
      kind: z.string()
    })
  ),
  /**
   * A pergunta parece estar num idioma e o código do projeto em outro (a busca casa palavras e não traduz). Texto pronto, do motor; nulo
   * quando não há o que avisar. Não muda o que a busca devolve.
   */
  languageNote: z.string().nullable(),
  /**
   * Quantos trechos a busca de texto do índice casa em cada área, contados até `window` (o que ele calculou de fato, não o total da área). Ausente quando o pedido não trouxe `areas`. A contagem não passa pela conferência de cada trecho contra as
   * regras de agora, então pode passar do que a lista entrega.
   */
  counts: z
    .object({
      window: z.number(),
      areas: z.array(
        z.object({
          area: z.string(),
          count: z.number(),
          /** O teto foi alcançado: há ao menos `count` trechos na área, e o índice parou de contar aí. */
          atLeast: z.boolean()
        })
      )
    })
    .optional()
});
/** Só caminhos e tamanhos: o conteúdo não sai do motor. */
export const projectKnowledgeSchema = z.object({
  projectId: z.string(),
  inspectedAt: z.string(),
  include: z.array(z.string()),
  exclude: z.array(z.string()),
  allowed: z.number(),
  files: z.array(
    z.object({ path: z.string(), chars: z.number(), state: z.enum(['indexed', 'outdated', 'pending', 'unknown']) })
  ),
  excluded: z.array(
    z.object({ reason: z.string(), label: z.string(), count: z.number(), examples: z.array(z.string()) })
  ),
  indexState: z.enum(['read', 'runtimeStopped', 'runtimeUnavailable', 'failed']),
  indexed: z.number(),
  outdated: z.number(),
  pending: z.number(),
  orphaned: z.number(),
  external: z.array(knowledgeExternalSourceSchema),
  memory: knowledgeMemorySchema,
  /** Arquivos permitidos que passam do teto de caracteres por arquivo: o índice tem só o começo deles. */
  cut: z.object({ count: z.number(), maxChars: z.number(), examples: z.array(z.string()) }),
  /** Nulo enquanto o índice do projeto nunca foi atualizado nesta máquina. */
  lastRefresh: knowledgeRefreshSchema.nullable().optional()
});

const architectureFindingSchema = z.object({
  code: z.string(),
  severity: z.enum(['warning', 'info']),
  title: z.string(),
  evidence: z.array(z.object({ path: z.string(), detail: z.string().nullable() }))
});

/**
 * A análise determinística do código e a avaliação que o agente da sessão gravou no projeto, conferida pelo
 * motor sem modelo. `assessment` é null enquanto o agente não gravou nada.
 */
const planCheckSchema = z.object({
  id: z.string(),
  description: z.string(),
  passed: z.boolean(),
  detail: z.string().nullable()
});

export const projectArchitectureSchema = z.object({
  architecture: z.object({
    report: z.object({
      projectId: z.string(),
      analyzedAt: z.string(),
      dotnetProjects: z.array(
        z.object({
          path: z.string(),
          name: z.string(),
          layer: z.string(),
          references: z.array(z.string()),
          frameworks: z.array(z.string()),
          tested: z.boolean()
        })
      ),
      frontends: z.array(
        z.object({
          root: z.string(),
          source: z.string(),
          folders: z.array(z.string()),
          features: z.array(z.string()),
          featureDependencies: z.array(z.string()),
          layerLint: z.boolean()
        })
      ),
      findings: z.array(architectureFindingSchema),
      ownImplementations: z.array(z.object({ name: z.string(), folder: z.string(), replaces: z.string() }))
    }),
    assessment: z
      .object({
        path: z.string(),
        summary: z.string().nullable(),
        conventions: z.array(z.object({ title: z.string(), files: z.array(z.string()) })),
        divergences: z.array(
          z.object({
            id: z.string(),
            title: z.string(),
            classification: z.string(),
            description: z.string(),
            files: z.array(z.string()),
            references: z.array(z.string()),
            findings: z.array(z.string()),
            recommendation: z.string()
          })
        ),
        checks: z.array(planCheckSchema),
        valid: z.boolean()
      })
      .nullable(),
    assessmentPath: z.string()
  })
});

const modernizationStepSchema = z.object({
  id: z.string(),
  title: z.string(),
  kind: z.string(),
  change: z.string(),
  divergences: z.array(z.string()),
  files: z.array(z.string()),
  dependsOn: z.array(z.string()),
  undo: z.string(),
  verification: z.string(),
  risk: z.string(),
  cost: z.string().nullable(),
  coexistence: z.string().nullable(),
  fingerprint: z.string(),
  /** Só nos passos de salto de versão. */
  upgrade: z
    .object({ finding: z.string(), from: z.string(), to: z.string(), breakingChanges: z.string() })
    .nullable()
    .optional(),
  /** A funcionalidade do legado que o passo entrega, pelo id que a leitura da paridade dá; nulo no passo sem vínculo. */
  capability: z.string().nullable().optional()
});

/** A pessoa concluiu o passo com os quatro portões passando. Vale para o texto do passo como foi aprovado. */
const modernizationCompletionSchema = z.object({
  capabilityId: z.string(),
  pairId: z.string(),
  decisionId: z.string(),
  completedAt: z.string()
});

/** Resposta de modernization.plan e modernization.decide: o plano do agente conferido e a decisão da pessoa por passo. */
export const projectModernizationSchema = z.object({
  modernization: z.object({
    assessment: z
      .object({
        valid: z.boolean(),
        divergences: z.array(z.object({ id: z.string(), title: z.string(), classification: z.string() }))
      })
      .nullable(),
    plan: z
      .object({
        path: z.string(),
        goal: z.string().nullable(),
        characterization: z.array(z.object({ behavior: z.string(), files: z.array(z.string()), test: z.string() })),
        steps: z.array(modernizationStepSchema),
        checks: z.array(planCheckSchema),
        valid: z.boolean(),
        /** O par de modernização que o plano cita; nulo quando nenhum passo entrega funcionalidade. */
        pairId: z.string().nullable().optional()
      })
      .nullable(),
    planPath: z.string(),
    steps: z.array(
      z.object({
        stepId: z.string(),
        status: z.enum(['pending', 'approved', 'rejected', 'changed']),
        decisionId: z.string().nullable(),
        recordedAt: z.string().nullable(),
        completion: modernizationCompletionSchema.nullable().optional()
      })
    ),
    /** O que está numa linha mais antiga que a recomendada, com o caminho de saltos e a página oficial de cada um. */
    versions: z
      .array(
        z.object({
          id: z.string(),
          root: z.string(),
          technologyId: z.string(),
          name: z.string(),
          version: z.string().nullable(),
          cycle: z.string(),
          status: z.string(),
          statusLabel: z.string(),
          eol: z.string().nullable(),
          target: z.string(),
          hops: z.array(z.object({ from: z.string(), to: z.string(), guide: z.string().nullable() }))
        })
      )
      .default([])
  })
});

export type ProjectArchitecture = z.infer<typeof projectArchitectureSchema>['architecture'];
export type ProjectModernization = z.infer<typeof projectModernizationSchema>['modernization'];
export type ModernizationStep = z.infer<typeof modernizationStepSchema>;
export type ArchitectureFinding = z.infer<typeof architectureFindingSchema>;
export type KnowledgeMemory = z.infer<typeof knowledgeMemorySchema>;
export type KnowledgeExternalSource = z.infer<typeof knowledgeExternalSourceSchema>;
export type ProjectKnowledge = z.infer<typeof projectKnowledgeSchema>;
export type KnowledgeRefresh = z.infer<typeof knowledgeRefreshSchema>;
export type KnowledgeRefreshStatus = z.infer<typeof knowledgeRefreshStatusSchema>;
export type KnowledgeMap = z.infer<typeof knowledgeMapSchema>;
export type KnowledgeGraph = z.infer<typeof knowledgeGraphSchema>;
export type KnowledgeSeries = z.infer<typeof knowledgeSeriesSchema>;
export type KnowledgeReach = z.infer<typeof knowledgeReachSchema>;
export type KnowledgeReachReport = NonNullable<KnowledgeReach['report']>;
export type KnowledgeReachItem = KnowledgeReachReport['dependents'][number];
export type KnowledgeSearch = z.infer<typeof knowledgeSearchSchema>;
export type KnowledgeSearchHit = KnowledgeSearch['hits'][number];
export type KnowledgeSearchCounts = NonNullable<KnowledgeSearch['counts']>;

const harnessStateSchema = z.enum(['intact', 'kept', 'modified', 'outOfScope', 'missing']);

export const harnessStatusSchema = z.object({
  projectId: z.string(),
  inspectedAt: z.string(),
  applied: z.boolean(),
  lockReadable: z.boolean(),
  engine: z.string().nullable(),
  aiEnvironment: z.string().nullable(),
  specificationVersion: z.string().nullable(),
  components: z.array(
    z.object({
      id: z.string(),
      label: z.string(),
      kind: z.string(),
      version: z.string(),
      state: harnessStateSchema,
      manageable: z.boolean(),
      files: z.array(z.object({ path: z.string(), mode: z.string(), state: harnessStateSchema })),
      /** Numa regra gerada da pasta Organização: o que o catálogo do motor tem de diferente do que ela registrou. */
      referenceChanges: z
        .array(z.string())
        .nullish()
        .transform((changes) => changes ?? [])
    })
  ),
  excluded: z.array(z.object({ id: z.string(), label: z.string(), manageable: z.boolean() })),
  intact: z.number(),
  kept: z.number(),
  modified: z.number(),
  missing: z.number()
});

export type HarnessStatus = z.infer<typeof harnessStatusSchema>;

export const harnessRevisionSchema = z.object({
  number: z.number(),
  runId: z.string(),
  kind: z.enum(['apply', 'revert']),
  at: z.string(),
  state: z.string(),
  rolledBack: z.boolean(),
  revertedByRunId: z.string().nullable(),
  revertsRunId: z.string().nullable(),
  components: z.array(
    z.object({
      id: z.string(),
      label: z.string(),
      created: z.array(z.string()),
      updated: z.array(z.string()),
      removed: z.array(z.string())
    })
  )
});

export const harnessRevisionsSchema = z.object({
  projectId: z.string(),
  appliedByEngine: z.string().nullable(),
  currentEngine: z.string(),
  revisions: z.array(harnessRevisionSchema)
});

export const harnessToolSchema = z.object({ name: z.string(), plain: z.string() });

export const componentSheetSchema = z.object({
  id: z.string(),
  kind: z.string(),
  title: z.string(),
  version: z.string(),
  whatItDoes: z.string(),
  whenItActs: z.string(),
  reads: z.array(z.string()),
  canChange: z.array(z.string()),
  /** Só agentes: as ferramentas que o próprio arquivo do agente declara. */
  tools: z.array(harnessToolSchema),
  origin: z.string(),
  files: z.array(z.string()),
  manageable: z.boolean(),
  /** As stacks a que o componente se dirige (dotnet, react, angular, javascript); vazio vale para qualquer projeto. Um motor anterior não manda o campo: vale como vazio. */
  stacks: z
    .array(z.string())
    .nullish()
    .transform((stacks) => stacks ?? [])
});

/**
 * `presence` é nulo sem projeto. `state` é o do pior dos arquivos e só existe se o componente está no lock; num excluído,
 * quer dizer que os arquivos ainda estão lá.
 */
export const catalogEntrySchema = z.object({
  sheet: componentSheetSchema,
  presence: z.string().nullable(),
  state: z.string().nullable()
});

export const harnessCatalogSchema = z.object({
  projectId: z.string().nullable(),
  applied: z.boolean().nullable(),
  entries: z.array(catalogEntrySchema)
});

/** Uma variável de ambiente do servidor. `referenced`: o valor vem do ambiente (`${NOME}`), não está escrito no arquivo. */
export const mcpEnvVarSchema = z.object({ name: z.string(), referenced: z.boolean() });

/** Onde há uma credencial escrita no arquivo (`env.NOME`, `args[2]`, `headers.NOME`, `url`). O valor nunca vem do motor. */
export const mcpLiteralSecretSchema = z.object({ where: z.string(), why: z.string() });

/** Um servidor MCP do `.mcp.json`. `runs`: o programa (stdio) ou só o servidor (http e sse). */
export const mcpServerSchema = z.object({
  name: z.string(),
  transport: z.string(),
  runs: z.string(),
  env: z.array(mcpEnvVarSchema),
  literalSecrets: z.array(mcpLiteralSecretSchema)
});

/** `readable` é falso se o `.mcp.json` existe mas não é um JSON válido. */
export const mcpInventorySchema = z.object({
  projectId: z.string(),
  present: z.boolean(),
  readable: z.boolean(),
  servers: z.array(mcpServerSchema)
});

/** Uma regra do hook de política, em palavras simples. `decision`: deny (bloqueia), ask (pergunta antes) ou allow (libera uma exceção). */
export const policyRuleSchema = z.object({ decision: z.string(), scope: z.string(), plain: z.string() });

export const agentPolicySchema = z.object({
  script: z.string(),
  watches: z.array(z.string()),
  rules: z.array(policyRuleSchema),
  limits: z.array(z.string())
});

export type AgentPolicy = z.infer<typeof agentPolicySchema>;
export type McpServer = z.infer<typeof mcpServerSchema>;
export type McpInventory = z.infer<typeof mcpInventorySchema>;
export type CatalogEntry = z.infer<typeof catalogEntrySchema>;
export type HarnessCatalog = z.infer<typeof harnessCatalogSchema>;
export type HarnessRevision = z.infer<typeof harnessRevisionSchema>;
export type HarnessRevisions = z.infer<typeof harnessRevisionsSchema>;
