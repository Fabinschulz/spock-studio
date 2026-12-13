import type { EngineClient } from '@/shared/api';
import { workspaceSessionResponseSchema, type WorkspaceSession, type WorkspaceSessionMessage } from '@/shared/schema';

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

/** Lê e grava a sessão conversacional do projeto; o Boot continua sendo o despacho. */
export function createWorkspaceSessionApi(client: EngineClient) {
  return {
    read: async (projectId: string): Promise<WorkspaceSession> =>
      (await client.request('workspace.session.read', { projectId }, workspaceSessionResponseSchema)).session,
    append: async (
      projectId: string,
      messages: readonly WorkspaceSessionAppendInput[] = [],
      crumbs: readonly WorkspaceSessionCrumbInput[] = []
    ): Promise<WorkspaceSession> =>
      (
        await client.request(
          'workspace.session.append',
          {
            projectId,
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
