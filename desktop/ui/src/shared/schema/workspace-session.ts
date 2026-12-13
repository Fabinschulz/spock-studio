import { z } from 'zod';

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
  attachments: z.array(workspaceSessionAttachmentSchema).default([])
});

/** Trilha de navegação a partir do Boot (rota + rótulo); opcional em sessões antigas. */
export const workspaceSessionCrumbSchema = z.object({
  route: z.string(),
  label: z.string(),
  at: z.string(),
  bootId: z.string().nullable().optional()
});

export const workspaceSessionSchema = z.object({
  contract: z.literal('workspace.session.v1'),
  projectId: z.string(),
  version: z.number().int().nonnegative(),
  updatedAt: z.string(),
  messages: z.array(workspaceSessionMessageSchema),
  crumbs: z.array(workspaceSessionCrumbSchema).default([])
});

export const workspaceSessionResponseSchema = z.object({
  session: workspaceSessionSchema
});

export type WorkspaceSessionAttachment = z.infer<typeof workspaceSessionAttachmentSchema>;
export type WorkspaceSessionMessage = z.infer<typeof workspaceSessionMessageSchema>;
export type WorkspaceSessionCrumb = z.infer<typeof workspaceSessionCrumbSchema>;
export type WorkspaceSession = z.infer<typeof workspaceSessionSchema>;
