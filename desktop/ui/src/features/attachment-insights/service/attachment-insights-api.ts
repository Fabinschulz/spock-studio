import type { EngineClient } from '@/shared/api';
import {
  attachmentGetSchema,
  attachmentInterpretSchema,
  attachmentListSchema,
  type AttachmentInsight,
  type AttachmentInterpretResult,
  type AttachmentList
} from '@/shared/schema';

import { integrationListSchema } from '@/shared/schema';
import { z } from 'zod';

interface TicketRef {
  projectId: string;
  key: string;
}

/** O motor devolve o ticket preparado; a tela só precisa saber que deu certo e recarrega a lista de anexos. */
const preparedTicketSchema = z.object({ ticket: z.object({}).passthrough() });

/** O projeto não tem integração do provedor do ticket: o texto já é dito à pessoa como está. */
export class NoIntegrationError extends Error {}

/**
 * Baixa os anexos do ticket (EP-1) pela integração do projeto que o trouxe. `source` é o provedor do item (`jira`): quem lista as tarefas
 * não carrega o id da integração, então ele sai da lista do projeto. Sem uma integração desse provedor, não há de onde baixar.
 */
export async function downloadTicketAttachments(
  client: EngineClient,
  ref: TicketRef & { source: string }
): Promise<void> {
  const { integrations } = await client.request(
    'integration.list',
    { projectId: ref.projectId },
    integrationListSchema
  );
  const source = ref.source.toLowerCase();
  const integration = integrations.find((item) => item.provider.toLowerCase() === source);
  if (!integration)
    throw new NoIntegrationError(`Este projeto não tem uma integração com ${ref.source} para baixar os anexos.`);
  await client.request(
    'integration.workitem.prepare',
    { projectId: ref.projectId, integrationId: integration.id, key: ref.key, downloadAttachments: true },
    preparedTicketSchema
  );
}

/** Os anexos baixados do ticket, o que já foi lido de cada um e se há modelo com visão. Só lê o que o Spock guardou. */
export async function listAttachments(client: EngineClient, ref: TicketRef): Promise<AttachmentList> {
  return client.request('integration.attachment.list', { ...ref }, attachmentListSchema);
}

/** A leitura completa de um anexo (texto extraído ou o que o modelo viu), ou nulo se ainda não há. */
export async function getAttachmentInsight(
  client: EngineClient,
  ref: TicketRef & { attachmentId: string }
): Promise<AttachmentInsight | null> {
  return (await client.request('integration.attachment.get', { ...ref }, attachmentGetSchema)).insight;
}

/**
 * Lê o anexo. Texto sai do arquivo no computador, sem modelo. Imagem só vai ao modelo com `confirmImageUpload` e para o provedor que a pessoa viu
 * (`provider`): o motor recusa se não bater. Nada é escrito no Jira.
 */
export async function interpretAttachment(
  client: EngineClient,
  ref: TicketRef & { attachmentId: string; confirmImageUpload?: boolean; provider?: string }
): Promise<AttachmentInterpretResult> {
  return client.request('integration.attachment.interpret', { ...ref }, attachmentInterpretSchema);
}
