import type { EngineClient } from '@/shared/api';
import {
  attachmentGetSchema,
  attachmentInterpretSchema,
  attachmentListSchema,
  type AttachmentInsight,
  type AttachmentInterpretResult,
  type AttachmentList
} from '@/shared/schema';

interface TicketRef {
  projectId: string;
  key: string;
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
