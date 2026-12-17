import { z } from 'zod';

/** De onde o contexto leu cada fato e quanto ele vale: `confirmed` foi lido ou gravado pela fonte; `inferred` é pista (chave no nome da branch). */
export const contextOriginSchema = z.object({
  source: z.string(),
  label: z.string(),
  asOf: z.string().nullable(),
  confidence: z.enum(['confirmed', 'inferred'])
});

export const workContextSchema = z.object({
  projectId: z.string(),
  projectName: z.string(),
  scope: z.enum(['pull_request', 'branch', 'default_branch', 'no_repository']),
  readAt: z.string(),
  git: z
    .object({
      origin: contextOriginSchema,
      state: z.string(),
      branch: z.string().nullable(),
      base: z.string().nullable(),
      staged: z.number(),
      modified: z.number(),
      untracked: z.number(),
      conflicted: z.number(),
      changedFiles: z.array(z.string()),
      changedFilesTotal: z.number()
    })
    .nullable(),
  pullRequest: z
    .object({
      origin: contextOriginSchema,
      number: z.string(),
      title: z.string(),
      state: z.string(),
      url: z.string(),
      headBranch: z.string(),
      baseBranch: z.string()
    })
    .nullable(),
  task: z
    .object({
      origin: contextOriginSchema,
      key: z.string(),
      title: z.string(),
      status: z.string(),
      url: z.string(),
      matchedBy: z.string()
    })
    .nullable(),
  gaps: z.array(z.object({ code: z.string(), message: z.string() }))
});

export const blockerCategorySchema = z.enum([
  'confirmed_block',
  'pending_dependency',
  'risk',
  'validation_not_run',
  'insufficient_info'
]);

export const blockerItemSchema = z.object({
  id: z.string(),
  title: z.string(),
  category: blockerCategorySchema,
  status: z.string(),
  impact: z.enum(['high', 'medium', 'low']),
  relation: z.enum(['current_work', 'project']),
  evidence: z.object({
    source: z.string(),
    label: z.string(),
    path: z.string().nullable(),
    line: z.number().nullable(),
    url: z.string().nullable(),
    excerpt: z.string(),
    asOf: z.string().nullable()
  }),
  nextAction: z.string()
});

export const blockerReportSchema = z.object({
  projectId: z.string(),
  scope: z.enum(['pull_request', 'branch', 'default_branch', 'no_repository']),
  readAt: z.string(),
  context: workContextSchema,
  items: z.array(blockerItemSchema),
  counts: z.object({
    confirmedBlocks: z.number(),
    pendingDependencies: z.number(),
    risks: z.number(),
    validationsNotRun: z.number(),
    insufficientInfo: z.number(),
    total: z.number().optional()
  }),
  otherInProject: z.number(),
  sources: z.array(
    z.object({
      id: z.string(),
      label: z.string(),
      state: z.enum(['consulted', 'unavailable', 'not_linked', 'not_applicable']),
      detail: z.string().nullable(),
      found: z.number()
    })
  ),
  limitations: z.array(z.string())
});

export type BlockerReport = z.infer<typeof blockerReportSchema>;
export type BlockerItem = z.infer<typeof blockerItemSchema>;
export type BlockerCategory = z.infer<typeof blockerCategorySchema>;
export type WorkContext = z.infer<typeof workContextSchema>;
