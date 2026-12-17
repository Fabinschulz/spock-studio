import { z } from 'zod';

import { conversationToolUseSchema } from './conversation';

/** Metadados de anexo na conversa (sem bytes). */
export const workspaceSessionAttachmentSchema = z.object({
  id: z.string(),
  name: z.string(),
  mediaType: z.string().nullable().optional(),
  byteLength: z.number().int().nonnegative().nullable().optional()
});

/** Sessão conversacional do Workspace (ADR-0019) - distinta do Boot e do Harness. */
export const workspaceSessionMessageSchema = z.object({
  id: z.string(),
  role: z.enum(['user', 'assistant']),
  text: z.string().nullable(),
  bootId: z.string().nullable(),
  at: z.string(),
  attachments: z.array(workspaceSessionAttachmentSchema).default([]),
  /** O que o motor leu para a resposta do turno de conversa; vazio no turno do Boot e em mensagens antigas. */
  tools: z.array(conversationToolUseSchema).default([])
});

/** Trilha de navegação a partir do Boot (rota + rótulo); opcional em sessões antigas. */
export const workspaceSessionCrumbSchema = z.object({
  route: z.string(),
  label: z.string(),
  at: z.string(),
  bootId: z.string().nullable().optional()
});

/** A conversa que existia antes de haver várias por projeto. */
export const DEFAULT_SESSION_ID = 'workspace';

export const workspaceSessionSchema = z.object({
  contract: z.literal('workspace.session.v1'),
  projectId: z.string(),
  sessionId: z.string().default(DEFAULT_SESSION_ID),
  title: z.string().nullable().optional(),
  createdAt: z.string().nullable().optional(),
  archivedAt: z.string().nullable().optional(),
  version: z.number().int().nonnegative(),
  updatedAt: z.string(),
  messages: z.array(workspaceSessionMessageSchema),
  crumbs: z.array(workspaceSessionCrumbSchema).default([])
});

export const workspaceSessionResponseSchema = z.object({
  session: workspaceSessionSchema
});

/** Uma linha da lista de conversas, sem as mensagens. */
export const workspaceSessionSummarySchema = z.object({
  sessionId: z.string(),
  title: z.string(),
  named: z.boolean(),
  createdAt: z.string().nullable().optional(),
  updatedAt: z.string(),
  archivedAt: z.string().nullable().optional(),
  messageCount: z.number().int().nonnegative()
});

export const workspaceSessionListResponseSchema = z.object({
  sessions: z.array(workspaceSessionSummarySchema)
});

export const workspaceSessionDeleteResponseSchema = z.object({ deleted: z.boolean() });

export type WorkspaceSessionSummary = z.infer<typeof workspaceSessionSummarySchema>;
export type WorkspaceSessionAttachment = z.infer<typeof workspaceSessionAttachmentSchema>;
export type WorkspaceSessionMessage = z.infer<typeof workspaceSessionMessageSchema>;
export type WorkspaceSessionCrumb = z.infer<typeof workspaceSessionCrumbSchema>;
export type WorkspaceSession = z.infer<typeof workspaceSessionSchema>;
