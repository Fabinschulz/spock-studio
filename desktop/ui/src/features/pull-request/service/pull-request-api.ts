import type { EngineClient } from '@/shared/api';
import { pullRequestViewResultSchema, type PullRequestView } from '@/shared/schema';

export interface PullRequestRef {
  projectId: string;
  /** O número do pull request no provedor. */
  number: string;
  /** Só quando o projeto tem mais de uma fonte de pull requests e a pessoa já sabe qual. */
  integrationId?: string;
  /** A chave e a branch da tarefa: o motor só liga o pull request à tarefa se uma delas o comprovar. */
  key?: string | null;
  branch?: string | null;
}

/** O pull request lido ao vivo no provedor. Só leitura: o motor não escreve nada no provedor por este método. */
export async function readPullRequest(client: EngineClient, ref: PullRequestRef): Promise<PullRequestView> {
  const params = {
    projectId: ref.projectId,
    number: ref.number,
    ...(ref.integrationId ? { integrationId: ref.integrationId } : {}),
    ...(ref.key ? { key: ref.key } : {}),
    ...(ref.branch ? { branch: ref.branch } : {})
  };
  return (await client.request('management.pullrequest.detail', params, pullRequestViewResultSchema)).view;
}
