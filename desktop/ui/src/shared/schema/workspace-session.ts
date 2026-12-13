import { z } from 'zod';

/** Sessão conversacional do Workspace (ADR-0019) - distinta do Boot e do Harness. */
export const workspaceSessionMessageSchema = z.object({
  id: z.string(),
  role: z.enum(['user', 'assistant']),
  text: z.string().nullable(),
  bootId: z.string().nullable(),
  at: z.string()
});

export const workspaceSessionSchema = z.object({
  contract: z.literal('workspace.session.v1'),
  projectId: z.string(),
  version: z.number().int().nonnegative(),
  updatedAt: z.string(),
  messages: z.array(workspaceSessionMessageSchema)
});

export const workspaceSessionResponseSchema = z.object({
  session: workspaceSessionSchema
});

export type WorkspaceSessionMessage = z.infer<typeof workspaceSessionMessageSchema>;
export type WorkspaceSession = z.infer<typeof workspaceSessionSchema>;
