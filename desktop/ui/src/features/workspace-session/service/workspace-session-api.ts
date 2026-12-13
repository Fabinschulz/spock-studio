import type { EngineClient } from '@/shared/api';
import {
  workspaceSessionResponseSchema,
  type WorkspaceSession,
  type WorkspaceSessionMessage
} from '@/shared/schema';

export type WorkspaceSessionAppendInput = {
  role: WorkspaceSessionMessage['role'];
  text?: string | null;
  bootId?: string | null;
};

/** Lê e grava a sessão conversacional do projeto; o Boot continua sendo o despacho. */
export function createWorkspaceSessionApi(client: EngineClient) {
  return {
    read: async (projectId: string): Promise<WorkspaceSession> =>
      (await client.request('workspace.session.read', { projectId }, workspaceSessionResponseSchema)).session,
    append: async (projectId: string, messages: readonly WorkspaceSessionAppendInput[]): Promise<WorkspaceSession> =>
      (
        await client.request(
          'workspace.session.append',
          {
            projectId,
            messages: messages.map((item) => ({
              role: item.role,
              ...(item.text != null && item.text !== '' ? { text: item.text } : {}),
              ...(item.bootId ? { bootId: item.bootId } : {})
            }))
          },
          workspaceSessionResponseSchema
        )
      ).session
  };
}

export type WorkspaceSessionApi = ReturnType<typeof createWorkspaceSessionApi>;
