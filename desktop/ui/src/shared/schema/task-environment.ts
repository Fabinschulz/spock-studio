import { z } from 'zod';

/**
 * O ambiente isolado de uma tarefa: a worktree que o Spock criou na pasta de dados dele, não dentro do projeto. `ready`: a
 * worktree existe e o git a conhece nesta branch; `absent`: não há nada. `created` só é verdadeiro na chamada que criou.
 */
export const taskEnvironmentSchema = z.object({
  projectId: z.string(),
  branch: z.string(),
  state: z.enum(['ready', 'absent']),
  /** A branch ou a referência de que a worktree partiu; nulo se o registro local se perdeu. */
  base: z.string().nullable(),
  worktreePath: z.string().nullable(),
  /** O pedido ao agente guardado ao lado da worktree. */
  briefPath: z.string().nullable(),
  created: z.boolean(),
  preparedAt: z.string().nullable()
});

export const taskEnvironmentResultSchema = z.object({ environment: taskEnvironmentSchema });

export type TaskEnvironment = z.infer<typeof taskEnvironmentSchema>;

/**
 * O que o motor sabe do agente que trabalha na tarefa, mesmo quando ele roda fora do aplicativo (Claude Code, IDE, Cursor, Codex, um script).
 * `status`: none (ninguém trabalhou), working, stalled (sem sinal há `stallAfterMinutes`), completed, failed ou blocked. Vem do git da worktree,
 * do pull request da branch e do que o agente avisou (`spock_task_progress`); nunca do navegador. `limitations` é o que o Spock não vê.
 */
export const agentMilestoneSchema = z.object({
  at: z.string(),
  phase: z.enum(['started', 'progress', 'done', 'failed', 'blocked']),
  source: z.enum(['agent', 'mcp']),
  note: z.string().nullable()
});

export const agentActivitySchema = z.object({
  projectId: z.string(),
  branch: z.string(),
  status: z.enum(['none', 'working', 'stalled', 'completed', 'failed', 'blocked']),
  environmentReady: z.boolean(),
  agent: z.string().nullable(),
  summary: z.string().nullable(),
  startedAt: z.string().nullable(),
  lastSignalAt: z.string().nullable(),
  finishedAt: z.string().nullable(),
  stallAfterMinutes: z.number(),
  baseBranch: z.string().nullable(),
  /** A base da tarefa é a branch de outra tarefa: o pull request é empilhado e a base dele não é a principal. */
  stacked: z.boolean(),
  work: z.object({
    branchExists: z.boolean(),
    commitsAhead: z.number(),
    head: z.string().nullable(),
    lastCommitAt: z.string().nullable(),
    uncommittedFiles: z.number(),
    lastChangeAt: z.string().nullable()
  }),
  /** `state` é `declared` quando só o agente falou e o provedor ainda não confirmou. */
  pullRequest: z
    .object({
      number: z.number(),
      url: z.string().nullable(),
      state: z.enum(['draft', 'open', 'merged', 'closed', 'declared']),
      base: z.string().nullable(),
      head: z.string().nullable(),
      source: z.string()
    })
    .nullable(),
  milestones: z.array(agentMilestoneSchema),
  limitations: z.array(z.string())
});

export const agentActivityResultSchema = z.object({ agent: agentActivitySchema });

export type AgentActivity = z.infer<typeof agentActivitySchema>;
export type AgentStatus = AgentActivity['status'];

/**
 * O harness que o projeto já tem, lido do disco pelo motor (instruções para o agente, skills, agentes, regras, gates, ciclo de
 * especificação). `configured`: instruções e mais alguma peça; `minimal`: só o arquivo de instruções ou peças soltas; `absent`:
 * nada. Os `gates` são caminhos: o motor não adivinha o comando de cada um.
 */
/**
 * O Harness que o Configurar aplicou na pasta do projeto está no commit de onde a tarefa parte? A worktree é um checkout desse
 * commit: o que ninguém commitou (`spock.yaml`, `.mcp.json`, hooks) não existe nela. `not_applied`: o projeto não tem Harness do
 * Spock aplicado; `versioned`: tudo está na base; `missing`: `missingFiles` não estão; `unknown`: não deu para conferir.
 */
export const harnessVersioningSchema = z.object({
  state: z.enum(['not_applied', 'versioned', 'missing', 'unknown']),
  missingFiles: z.array(z.string()),
  message: z.string()
});

/**
 * O que o repositório já traz da inteligência do Spock (Harness, regras, MCP) e o que falta configurar nesta máquina. `ready`:
 * manifesto íntegro; `attention`: algum arquivo editado, ausente ou com segredo; `not_applied`: o projeto não tem Harness do Spock.
 * `pending` é o que a pessoa faz neste computador (nunca vai ao repositório); `attention` lista o que revisar.
 */
export const intelligenceInspectionSchema = z.object({
  state: z.enum(['not_applied', 'ready', 'attention']),
  engine: z.string().nullable(),
  specificationVersion: z.string().nullable(),
  assets: z.array(
    z.object({
      category: z.string(),
      label: z.string(),
      total: z.number(),
      intact: z.number(),
      attention: z.number()
    })
  ),
  pending: z.array(z.string()),
  attention: z.array(z.string()),
  /** Arquivos que o repositório trouxe e que estão como o Spock os gravou. */
  recovered: z.number().default(0),
  /** O que o Spock conferiu sem executar código do projeto: `ok`, `pending` (falta algo nesta máquina) ou `attention` (revisar). */
  checks: z
    .array(
      z.object({
        id: z.string(),
        label: z.string(),
        status: z.enum(['ok', 'pending', 'attention']),
        detail: z.string(),
        nextStep: z.string().nullable()
      })
    )
    .default([]),
  /** O que fazer agora, numa frase; nulo sem Harness. */
  nextStep: z.string().nullable().default(null)
});

/**
 * A inteligência que nasceu durante a tarefa e que o `spock.lock` não lista: conhecimento, decisões, arquitetura, skills, regras e agentes.
 * `kind`: knowledge, decision, architecture, skill, rule ou agent. `change`: created, modified ou removed. `origin`: spock, agent ou
 * person (pelo que o git prova). `committed` falso: só existe na pasta da tarefa e ainda não vai no PR. `reason` presente: o conteúdo não
 * pode ser versionado (segredo ou caminho da máquina). Só informação: o Spock não commita nada por causa dela.
 */
export const executionIntelligenceSchema = z.object({
  items: z.array(
    z.object({
      path: z.string(),
      category: z.string(),
      kind: z.string(),
      change: z.enum(['created', 'modified', 'removed']),
      origin: z.enum(['spock', 'agent', 'person']),
      committed: z.boolean(),
      reason: z.string().nullable()
    })
  ),
  counts: z.object({
    created: z.number(),
    modified: z.number(),
    removed: z.number(),
    attention: z.number(),
    inPullRequest: z.number(),
    uncommitted: z.number()
  }),
  truncated: z.boolean()
});

export const executionIntelligenceResultSchema = z.object({ intelligence: executionIntelligenceSchema });

export const projectHarnessSchema = z.object({
  projectId: z.string(),
  state: z.enum(['configured', 'minimal', 'absent']),
  instructions: z.array(z.string()),
  skills: z.array(z.string()),
  agents: z.array(z.string()),
  rules: z.array(z.string()),
  gates: z.array(z.string()),
  hooks: z.boolean(),
  specCycle: z.boolean(),
  managedBySpock: z.boolean(),
  /** Ausente num motor anterior a esta conferência, e nulo quando a leitura não a fez. */
  versioning: harnessVersioningSchema.nullish(),
  /** Ausente num motor anterior à persistência da inteligência, e nulo fora do `taskenv.harness`. */
  intelligence: intelligenceInspectionSchema.nullish()
});

export const projectHarnessResultSchema = z.object({ harness: projectHarnessSchema });

export type ProjectHarness = z.infer<typeof projectHarnessSchema>;
export type IntelligenceInspection = z.infer<typeof intelligenceInspectionSchema>;
export type ExecutionIntelligence = z.infer<typeof executionIntelligenceSchema>;
