import { z } from 'zod';
import { projectHarnessSchema } from './task-environment';

/**
 * A preparação do repositório de uma tarefa (métodos `repo.*` do motor): qual repositório, de onde a branch parte, o ambiente
 * isolado em que o agente trabalha. O motor nunca altera a pasta original; o que precisa da pessoa vem como `decision`.
 */

/**
 * O que o Spock levou da pasta do projeto para a branch da tarefa, num commit só da inteligência. `carried`: levado e commitado;
 * `reused`: já estava na base; `uncommitted`: gravado sem commit; `failed`: nada foi gravado; `not_applied`: sem Harness.
 * Ação de cada item: `carry`, `update`, `reused`, `kept`, `conflict`, `modified`, `blocked` ou `excluded`.
 */
export const intelligenceCarrySchema = z.object({
  state: z.enum(['not_applied', 'carried', 'reused', 'uncommitted', 'failed']),
  items: z.array(
    z.object({
      path: z.string(),
      category: z.string(),
      component: z.string(),
      action: z.string(),
      reason: z.string().nullable()
    })
  ),
  counts: z.object({
    created: z.number(),
    updated: z.number(),
    reused: z.number(),
    attention: z.number(),
    /** Criados e atualizados que estão num commit da branch e, por isso, vão no PR. */
    inPullRequest: z.number().default(0)
  }),
  commit: z.string().nullable(),
  localSetup: z.array(z.string()),
  message: z.string()
});

const gitTreeSchema = z.object({
  staged: z.number(),
  modified: z.number(),
  untracked: z.number(),
  conflicted: z.number(),
  clean: z.boolean()
});

export const localRepositoryStateSchema = z.object({
  state: z.enum(['ok', 'directory_missing', 'not_repository', 'git_unavailable']),
  reason: z.string().nullable(),
  remote: z.string().nullable(),
  branch: z.string().nullable(),
  detached: z.boolean(),
  head: z.string().nullable(),
  tree: gitTreeSchema.nullable(),
  upstreamAhead: z.number().nullable(),
  upstreamBehind: z.number().nullable()
});

export const repositoryCandidateSchema = z.object({
  projectId: z.string(),
  displayName: z.string(),
  remote: z.string().nullable(),
  source: z.string(),
  reason: z.string()
});

/** `ready`: projeto local pronto; `to_clone`: só há o endereço, o Spock clona; `needs_choice`: a pessoa escolhe entre candidatos. */
export const repositoryResolutionSchema = z.object({
  state: z.enum(['ready', 'to_clone', 'needs_choice', 'needs_repository', 'unavailable']),
  source: z.string().nullable(),
  projectId: z.string().nullable(),
  displayName: z.string().nullable(),
  remote: z.string().nullable(),
  remoteUrl: z.string().nullable(),
  local: localRepositoryStateSchema.nullable(),
  candidates: z.array(repositoryCandidateSchema),
  code: z.string().nullable(),
  reason: z.string().nullable()
});

export const preparationStepSchema = z.object({
  id: z.string(),
  label: z.string(),
  status: z.enum(['done', 'skipped', 'warning', 'failed']),
  detail: z.string().nullable()
});

export const preparationDecisionSchema = z.object({
  code: z.string(),
  question: z.string(),
  options: z.array(z.object({ value: z.string(), label: z.string() }))
});

/**
 * O índice do Spock para este projeto leu o commit-base? `current`: sim; `behind`: leu um commit anterior; `ahead`: leu um que a base
 * ainda não tem; `diverged`: caminhos diferentes; `unrelated`: o commit não existe neste repositório (outro repositório ou histórico
 * reescrito: não usar o contexto dele); `unknown`: o índice não registrou o commit.
 */
export const indexFreshnessSchema = z.object({
  state: z.enum(['current', 'behind', 'ahead', 'diverged', 'unrelated', 'unknown']),
  indexedCommit: z.string().nullable(),
  baseCommit: z.string().nullable(),
  commitsBehind: z.number().nullable(),
  message: z.string(),
  trustworthy: z.boolean()
});

export const preparedWorkspaceSchema = z.object({
  workspaceId: z.string(),
  kind: z.enum(['local', 'clone']),
  projectId: z.string(),
  repositoryUrl: z.string().nullable(),
  baseBranch: z.string(),
  baseRef: z.string(),
  baseCommit: z.string().nullable(),
  workBranch: z.string(),
  workingDirectory: z.string(),
  briefPath: z.string(),
  created: z.boolean(),
  originalTree: z
    .object({ branch: z.string().nullable(), clean: z.boolean(), changed: z.number(), untracked: z.number() })
    .nullable(),
  /** `fetched`: buscada agora; `offline`: a busca falhou, vale a última versão conhecida; `skipped`; `resumed`. */
  baseFreshness: z.enum(['fetched', 'offline', 'skipped', 'resumed']),
  harness: projectHarnessSchema,
  warnings: z.array(z.string()),
  index: indexFreshnessSchema.nullable(),
  /** Ausente num motor anterior à persistência da inteligência. */
  intelligence: intelligenceCarrySchema.nullish()
});

export const preparationOutcomeSchema = z.object({
  state: z.enum(['ready', 'needs_decision', 'needs_repository', 'blocked']),
  workspace: preparedWorkspaceSchema.nullable(),
  resolution: repositoryResolutionSchema.nullable(),
  decision: preparationDecisionSchema.nullable(),
  code: z.string().nullable(),
  message: z.string().nullable(),
  steps: z.array(preparationStepSchema)
});

/** Uma branch que pode servir de base. `task`: é a de outra tarefa do Spock (empilhar a tarefa sobre um PR ainda aberto). */
export const baseBranchOptionSchema = z.object({
  name: z.string(),
  local: z.boolean(),
  remote: z.boolean(),
  task: z.boolean()
});

/** As branches que servem de base e a que a regra escolheria (`default`, nula se nenhuma das três da regra existe). */
export const baseBranchOptionsSchema = z.object({
  default: z.string().nullable(),
  branches: z.array(baseBranchOptionSchema)
});

/** `bases` só vem com o projeto local pronto; um motor antigo não o manda. */
export const repositoryResolveResultSchema = z.object({
  resolution: repositoryResolutionSchema,
  bases: baseBranchOptionsSchema.nullish()
});
export const repositoryPrepareResultSchema = z.object({ outcome: preparationOutcomeSchema });

export const gitHubRepositorySchema = z.object({
  fullName: z.string(),
  private: z.boolean(),
  defaultBranch: z.string().nullable(),
  description: z.string().nullable(),
  pushedAt: z.string().nullable(),
  url: z.string()
});

export const gitHubCatalogSchema = z.object({
  state: z.enum(['ok', 'not_connected', 'unauthorized']),
  source: z.string(),
  repositories: z.array(gitHubRepositorySchema),
  truncated: z.boolean(),
  reason: z.string().nullable()
});

export const repositoryCatalogResultSchema = z.object({ catalog: gitHubCatalogSchema });

export const discardAssessmentSchema = z.object({ safe: z.boolean(), reasons: z.array(z.string()) });

export const workspaceEntrySchema = z.object({
  workspaceId: z.string(),
  projectId: z.string().nullable(),
  branch: z.string(),
  baseBranch: z.string().nullable(),
  baseCommit: z.string().nullable(),
  kind: z.string().nullable(),
  repositoryUrl: z.string().nullable(),
  preparedAt: z.string().nullable(),
  state: z.enum(['ready', 'gone', 'legacy']),
  assessment: discardAssessmentSchema,
  /** A última mexida: o preparo ou o último commit da própria tarefa, o que for mais recente. */
  lastActivityAt: z.string().nullable()
});

export const repositoryWorkspacesResultSchema = z.object({ workspaces: z.array(workspaceEntrySchema) });

export const repositoryDiscardResultSchema = z.object({
  result: z.object({ workspaceId: z.string(), branch: z.string(), discarded: z.boolean(), evidenceFolder: z.string() })
});

export const cleanupCandidateSchema = z.object({
  workspaceId: z.string(),
  projectId: z.string(),
  projectName: z.string(),
  branch: z.string(),
  idleDays: z.number(),
  state: z.enum(['ready', 'gone', 'legacy'])
});

export const cleanupKeptSchema = z.object({
  workspaceId: z.string(),
  projectId: z.string().nullable(),
  branch: z.string(),
  idleDays: z.number(),
  reasons: z.array(z.string())
});

export const cloneCandidateSchema = z.object({
  cloneId: z.string(),
  projectId: z.string(),
  repository: z.string(),
  idleDays: z.number()
});

export const cloneKeptSchema = z.object({
  cloneId: z.string(),
  repository: z.string().nullable(),
  reasons: z.array(z.string())
});

/**
 * O que a limpeza em lote oferece. `workspaces` e `clones` são os abandonados e seguros; `workspacesKept` e `clonesKept` são os que
 * passaram da idade mas têm o que perder (ou não são do Spock apagar), com o motivo. `recent` não passou da idade.
 */
export const cleanupPlanSchema = z.object({
  minIdleDays: z.number(),
  workspaces: z.array(cleanupCandidateSchema),
  workspacesKept: z.array(cleanupKeptSchema),
  recent: z.number(),
  cloneMinIdleDays: z.number(),
  clones: z.array(cloneCandidateSchema),
  clonesKept: z.array(cloneKeptSchema)
});

export const repositoryCleanupPlanResultSchema = z.object({ plan: cleanupPlanSchema });

export const repositoryCleanupOutcomeResultSchema = z.object({
  outcome: z.object({
    results: z.array(
      z.object({
        id: z.string(),
        kind: z.enum(['workspace', 'clone']),
        removed: z.boolean(),
        reason: z.string().nullable()
      })
    )
  })
});

export const autoCleanupResultSchema = z.object({
  autoCleanup: z.object({
    settings: z.object({ enabled: z.boolean(), minIdleDays: z.number().int() }),
    lastRun: z
      .object({
        at: z.string(),
        removed: z.array(z.object({ workspaceId: z.string(), projectName: z.string(), branch: z.string() })),
        failed: z.array(z.string()),
        /** Os clones gerenciados que saíram; ausente em motor anterior à limpeza de clones. */
        clones: z
          .array(z.object({ cloneId: z.string(), repository: z.string() }))
          .nullish()
          .transform((clones) => clones ?? [])
      })
      .nullable(),
    ran: z.boolean()
  })
});

export type AutoCleanupState = z.infer<typeof autoCleanupResultSchema>['autoCleanup'];
export type RepositoryResolution = z.infer<typeof repositoryResolutionSchema>;
export type PreparationOutcome = z.infer<typeof preparationOutcomeSchema>;
export type IntelligenceCarry = z.infer<typeof intelligenceCarrySchema>;
export type PreparedWorkspace = z.infer<typeof preparedWorkspaceSchema>;
export type BaseBranchOption = z.infer<typeof baseBranchOptionSchema>;
export type BaseBranchOptions = z.infer<typeof baseBranchOptionsSchema>;
export type GitHubCatalog = z.infer<typeof gitHubCatalogSchema>;
export type PreparationDecision = z.infer<typeof preparationDecisionSchema>;
export type WorkspaceEntry = z.infer<typeof workspaceEntrySchema>;
export type CleanupPlan = z.infer<typeof cleanupPlanSchema>;
export type CleanupOutcome = z.infer<typeof repositoryCleanupOutcomeResultSchema>['outcome'];
