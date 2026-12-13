import type { EngineClient } from '@/shared/api';
import {
  prCancelResultSchema,
  prConfirmResultSchema,
  prPrepareResultSchema,
  type PrAction,
  type PrMergeMethod,
  type PrProposal,
  type PrResult
} from '@/shared/schema';

export interface PrPrepareInput {
  action: PrAction;
  /** Ausente só ao criar: as demais ações mexem num pull request que já existe. */
  number?: number;
  integrationId?: string;
  taskId?: string | null;
  /** Só ao criar. */
  head?: string;
  base?: string;
  draft?: boolean;
  /** Criar e atualizar. Em branco ao criar, o motor propõe um rascunho feito da tarefa e das evidências do ciclo. */
  title?: string;
  /** Corpo do PR, texto do comentário ou motivo do pedido de alterações. */
  body?: string;
  mergeMethod?: PrMergeMethod;
}

// O ator é sempre a pessoa: estes métodos não existem para o agente (nenhum está no MCP nem no Boot).
const ACTOR = 'person';

function clean<T extends object>(value: T): Partial<T> {
  return Object.fromEntries(
    Object.entries(value).filter(([, item]) => item !== undefined && item !== null)
  ) as Partial<T>;
}

/** Revisa a ação: nada é enviado ao provedor. Devolve exatamente o que seria enviado, as pré-condições e a confirmação de uso único. */
export async function prepareAction(
  client: EngineClient,
  projectId: string,
  input: PrPrepareInput
): Promise<PrProposal> {
  const params = { projectId, actor: ACTOR, ...clean(input) };
  return (await client.request('management.pullrequest.prepare', params, prPrepareResultSchema)).proposal;
}

/** Confirma o que a tela mostrou: o motor recusa se a ação, o pull request ou o hash do conteúdo forem outros. */
export async function confirmAction(client: EngineClient, projectId: string, proposal: PrProposal): Promise<PrResult> {
  if (!proposal.confirmationId) throw new Error('A revisão não pode ser confirmada.');
  const params = {
    projectId,
    actor: ACTOR,
    confirmationId: proposal.confirmationId,
    action: proposal.action,
    contentHash: proposal.contentHash,
    ...(proposal.target.number === null ? {} : { number: proposal.target.number })
  };
  return (await client.request('management.pullrequest.confirm', params, prConfirmResultSchema)).result;
}

/** Descarta a confirmação que a pessoa não vai usar. Não escreve nada no provedor. */
export async function cancelAction(client: EngineClient, projectId: string, confirmationId: string): Promise<void> {
  await client.request('management.pullrequest.cancel', { projectId, confirmationId }, prCancelResultSchema);
}
