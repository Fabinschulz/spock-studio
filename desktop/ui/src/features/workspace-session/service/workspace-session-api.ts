import type { EngineClient } from '@/shared/api';
import {
  workspaceSessionDeleteResponseSchema,
  workspaceSessionListResponseSchema,
  workspaceSessionResponseSchema,
  type WorkspaceSession,
  type WorkspaceSessionMessage,
  type WorkspaceSessionSummary
} from '@/shared/schema';

export type WorkspaceSessionAttachmentInput = {
  name: string;
  mediaType?: string | null;
  byteLength?: number | null;
};

export type WorkspaceSessionAppendInput = {
  role: WorkspaceSessionMessage['role'];
  text?: string | null;
  bootId?: string | null;
  attachments?: readonly WorkspaceSessionAttachmentInput[];
};

export type WorkspaceSessionCrumbInput = {
  route: string;
  label: string;
  bootId?: string | null;
};

export type WorkspaceSessionListOptions = {
  query?: string;
  includeArchived?: boolean;
};

const sessionParam = (sessionId?: string | null) => (sessionId ? { sessionId } : {});

/**
 * Lê e grava as conversas do projeto; o Boot continua sendo o despacho. Sem `sessionId`, vale a conversa padrão,
 * a que existia antes de haver várias.
 */
export function createWorkspaceSessionApi(client: EngineClient) {
  return {
    read: async (projectId: string, sessionId?: string | null): Promise<WorkspaceSession> =>
      (
        await client.request(
          'workspace.session.read',
          { projectId, ...sessionParam(sessionId) },
          workspaceSessionResponseSchema
        )
      ).session,
    list: async (projectId: string, options: WorkspaceSessionListOptions = {}): Promise<WorkspaceSessionSummary[]> =>
      (
        await client.request(
          'workspace.session.list',
          {
            projectId,
            ...(options.query?.trim() ? { query: options.query.trim() } : {}),
            ...(options.includeArchived ? { includeArchived: true } : {})
          },
          workspaceSessionListResponseSchema
        )
      ).sessions,
    create: async (projectId: string, title?: string): Promise<WorkspaceSession> =>
      (
        await client.request(
          'workspace.session.create',
          { projectId, ...(title?.trim() ? { title: title.trim() } : {}) },
          workspaceSessionResponseSchema
        )
      ).session,
    rename: async (projectId: string, sessionId: string, title: string): Promise<WorkspaceSession> =>
      (
        await client.request(
          'workspace.session.rename',
          { projectId, sessionId, title },
          workspaceSessionResponseSchema
        )
      ).session,
    archive: async (projectId: string, sessionId: string, archived: boolean): Promise<WorkspaceSession> =>
      (
        await client.request(
          'workspace.session.archive',
          { projectId, sessionId, archived },
          workspaceSessionResponseSchema
        )
      ).session,
    remove: async (projectId: string, sessionId: string): Promise<boolean> =>
      (await client.request('workspace.session.delete', { projectId, sessionId }, workspaceSessionDeleteResponseSchema))
        .deleted,
    append: async (
      projectId: string,
      messages: readonly WorkspaceSessionAppendInput[] = [],
      crumbs: readonly WorkspaceSessionCrumbInput[] = [],
      sessionId?: string | null
    ): Promise<WorkspaceSession> =>
      (
        await client.request(
          'workspace.session.append',
          {
            projectId,
            ...sessionParam(sessionId),
            ...(messages.length > 0
              ? {
                  messages: messages.map((item) => ({
                    role: item.role,
                    ...(item.text != null && item.text !== '' ? { text: item.text } : {}),
                    ...(item.bootId ? { bootId: item.bootId } : {}),
                    ...(item.attachments && item.attachments.length > 0
                      ? {
                          attachments: item.attachments.map((attachment) => ({
                            name: attachment.name,
                            ...(attachment.mediaType ? { mediaType: attachment.mediaType } : {}),
                            ...(attachment.byteLength != null ? { byteLength: attachment.byteLength } : {})
                          }))
                        }
                      : {})
                  }))
                }
              : {}),
            ...(crumbs.length > 0
              ? {
                  crumbs: crumbs.map((item) => ({
                    route: item.route,
                    label: item.label,
                    ...(item.bootId ? { bootId: item.bootId } : {})
                  }))
                }
              : {})
          },
          workspaceSessionResponseSchema
        )
      ).session
  };
}

export type WorkspaceSessionApi = ReturnType<typeof createWorkspaceSessionApi>;
