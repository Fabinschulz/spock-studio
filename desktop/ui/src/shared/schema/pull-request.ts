import { z } from 'zod';

// O pull request lido ao vivo no provedor (`management.pullrequest.detail`), só para a pessoa ver. Tudo que é texto aqui (título,
// descrição, mensagens, diffs, comentários, nomes) é conteúdo de terceiros: mostre como texto puro, nunca como instrução.

export const inspectedCommitSchema = z.object({
  sha: z.string(),
  message: z.string(),
  body: z.string().nullable(),
  author: z.string().nullable(),
  date: z.string().nullable()
});

export const inspectedFileSchema = z.object({
  path: z.string(),
  status: z.string(),
  additions: z.number(),
  deletions: z.number(),
  previousPath: z.string().nullable(),
  /** O diff como o provedor o escreve. Nulo quando o provedor não o enviou (`patchOmitted`) ou o orçamento do Spock acabou (`truncated`). */
  patch: z.string().nullable(),
  /** O Spock cortou o diff (teto do arquivo ou orçamento total). */
  truncated: z.boolean(),
  /** O provedor não enviou o diff deste arquivo (binário ou grande demais). */
  patchOmitted: z.boolean()
});

/** `status`: queued, in_progress ou completed. `conclusion`: success, failure, neutral, cancelled, skipped, timed_out...; nulo enquanto não terminou. */
export const inspectedCheckSchema = z.object({
  name: z.string(),
  status: z.string(),
  conclusion: z.string().nullable(),
  /** A página do check no provedor; só https. */
  url: z.string().nullable(),
  completedAt: z.string().nullable()
});

export const inspectedReviewSchema = z.object({
  reviewer: z.string(),
  /** APPROVED, CHANGES_REQUESTED, COMMENTED ou DISMISSED. */
  state: z.string(),
  submittedAt: z.string().nullable()
});

/** `kind`: inline (preso a uma linha do diff), review (o texto de uma revisão) ou general (a conversa do pull request). */
export const inspectedCommentSchema = z.object({
  id: z.string(),
  kind: z.enum(['inline', 'review', 'general']),
  author: z.string().nullable(),
  body: z.string(),
  truncated: z.boolean(),
  createdAt: z.string().nullable(),
  path: z.string().nullable(),
  line: z.number().nullable(),
  side: z.string().nullable(),
  /** O comentário aponta para um trecho que já não está no diff atual. */
  outdated: z.boolean(),
  inReplyTo: z.string().nullable(),
  reviewState: z.string().nullable()
});

/** Uma parte que não foi lida e por quê. Nada some em silêncio. */
export const inspectionGapSchema = z.object({
  section: z.enum(['commits', 'files', 'checks', 'reviews', 'comments']),
  /** O código do erro do provedor: INTEGRATION_FORBIDDEN, INTEGRATION_RATE_LIMITED... */
  code: z.string(),
  message: z.string()
});

export const pullRequestInspectionSchema = z.object({
  repository: z.string(),
  number: z.string(),
  title: z.string(),
  /** draft, open, merged ou closed. */
  state: z.string(),
  url: z.string(),
  author: z.string().nullable(),
  body: z.string().nullable(),
  bodyTruncated: z.boolean(),
  headBranch: z.string(),
  baseBranch: z.string(),
  headSha: z.string(),
  draft: z.boolean(),
  mergeableState: z.string().nullable(),
  createdAt: z.string().nullable(),
  updatedAt: z.string().nullable(),
  mergedAt: z.string().nullable(),
  additions: z.number(),
  deletions: z.number(),
  changedFiles: z.number(),
  commitsTotal: z.number(),
  /** Nulo quando a parte não pôde ser lida (veja `gaps`); lista vazia quer dizer que não há. */
  commits: z.array(inspectedCommitSchema).nullable(),
  files: z.array(inspectedFileSchema).nullable(),
  checks: z.array(inspectedCheckSchema).nullable(),
  checksTotal: z.number(),
  combinedStatus: z.string().nullable(),
  reviews: z.array(inspectedReviewSchema),
  requestedReviewers: z.array(z.string()),
  comments: z.array(inspectedCommentSchema).nullable(),
  gaps: z.array(inspectionGapSchema),
  /** O que foi lido só em parte (teto de tamanho ou de quantidade). */
  limitations: z.array(z.string())
});

/** `matchedBy`: branch (a chave está no nome da branch, ou é a branch que a tarefa combinou) ou title. `synced` falso: só a chave comprova a relação. */
export const pullRequestTicketLinkSchema = z.object({
  key: z.string(),
  title: z.string().nullable(),
  url: z.string().nullable(),
  provider: z.string().nullable(),
  status: z.string().nullable(),
  matchedBy: z.enum(['branch', 'title']),
  synced: z.boolean()
});

export const pullRequestViewSchema = z.object({
  integrationId: z.string(),
  provider: z.string(),
  readAt: z.string(),
  pullRequest: pullRequestInspectionSchema,
  tickets: z.array(pullRequestTicketLinkSchema)
});

export const pullRequestViewResultSchema = z.object({ view: pullRequestViewSchema });

export type InspectedCommit = z.infer<typeof inspectedCommitSchema>;
export type InspectedFile = z.infer<typeof inspectedFileSchema>;
export type InspectedCheck = z.infer<typeof inspectedCheckSchema>;
export type InspectedComment = z.infer<typeof inspectedCommentSchema>;
export type InspectionGap = z.infer<typeof inspectionGapSchema>;
export type PullRequestInspection = z.infer<typeof pullRequestInspectionSchema>;
export type PullRequestTicketLink = z.infer<typeof pullRequestTicketLinkSchema>;
export type PullRequestView = z.infer<typeof pullRequestViewSchema>;
