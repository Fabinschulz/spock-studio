import { z } from 'zod';

// A leitura dos anexos baixados do ticket (`integration.attachment.list|get|interpret`). Os textos (rótulo, motivo, resumo) vêm prontos do
// motor; o resumo e a leitura de uma imagem são interpretação de um modelo, nunca fato verificado, e nenhuma resposta traz a imagem.

/** `text`: texto extraído pelo motor, sem modelo. `vision`: imagem lida por um modelo com visão, só com a confirmação da pessoa. */
export const insightKindSchema = z.enum(['text', 'vision']);
export type InsightKind = z.infer<typeof insightKindSchema>;

export const insightBasisSchema = z.enum(['deterministic_extraction', 'model_interpretation']);

/** `unavailable`: o arquivo foi lido e não deu texto (por exemplo, PDF digitalizado); o motivo vai em `code` e `reason`. */
export const insightStatusSchema = z.enum(['ready', 'unavailable']);

export const insightSummarySchema = z.object({
  kind: insightKindSchema,
  basis: insightBasisSchema,
  /** Já diz de onde veio: "Interpretação por modelo, não é fato verificado" ou "Texto extraído do arquivo, sem modelo". */
  label: z.string(),
  status: insightStatusSchema,
  code: z.string().nullable(),
  reason: z.string().nullable(),
  method: z.string(),
  provider: z.string().nullable(),
  model: z.string().nullable(),
  createdAt: z.string(),
  summary: z.string().nullable(),
  secretsMasked: z.number(),
  chars: z.number().nullable(),
  pages: z.number().nullable(),
  truncated: z.boolean().nullable()
});
export type InsightSummary = z.infer<typeof insightSummarySchema>;

export const visionReadingSchema = z.object({
  screenKind: z.string(),
  components: z.array(z.object({ name: z.string(), kind: z.string(), text: z.string().nullable() })),
  fields: z.array(z.object({ label: z.string(), type: z.string(), value: z.string().nullable() })),
  states: z.array(z.string()),
  visibleTexts: z.array(z.string()),
  errors: z.array(z.string()),
  flow: z.array(z.string()),
  uncertainties: z.array(z.string())
});
export type VisionReading = z.infer<typeof visionReadingSchema>;

export const insightSchema = insightSummarySchema.extend({
  projectId: z.string(),
  key: z.string(),
  attachmentId: z.string(),
  attachmentName: z.string(),
  attachmentSha256: z.string(),
  size: z.number(),
  mimeType: z.string(),
  text: z.object({ text: z.string(), pages: z.number(), chars: z.number(), truncated: z.boolean() }).nullable(),
  vision: visionReadingSchema.nullable()
});
export type AttachmentInsight = z.infer<typeof insightSchema>;

/** `reader`: quem leria o arquivo (`text` pelo motor, `vision` por modelo) ou nulo quando o tipo não tem leitor. */
export const attachmentRowSchema = z.object({
  id: z.string(),
  name: z.string(),
  mimeType: z.string().nullable(),
  size: z.number(),
  /** `downloaded`, `not_downloaded`, `refused` ou `failed`: o estado do download. */
  state: z.string(),
  code: z.string().nullable(),
  reason: z.string().nullable(),
  sha256: z.string().nullable(),
  reader: z.enum(['text', 'vision']).nullable(),
  /** O arquivo mudou depois da leitura: ela não vale mais para este ticket. */
  stale: z.boolean(),
  insight: insightSummarySchema.nullable()
});
export type AttachmentRow = z.infer<typeof attachmentRowSchema>;

/** O modelo que leria uma imagem agora, ou o motivo de não haver (`vision_unavailable`). */
export const visionAvailabilitySchema = z.object({
  available: z.boolean(),
  provider: z.string().nullable(),
  providerName: z.string().nullable(),
  model: z.string().nullable(),
  code: z.string().nullable(),
  reason: z.string().nullable()
});
export type VisionAvailability = z.infer<typeof visionAvailabilitySchema>;

export const attachmentListSchema = z.object({
  key: z.string(),
  vision: visionAvailabilitySchema,
  attachments: z.array(attachmentRowSchema)
});
export type AttachmentList = z.infer<typeof attachmentListSchema>;

export const attachmentGetSchema = z.object({ insight: insightSchema.nullable() });

/** `failed`: falha passageira do provedor, nada foi gravado. `unavailable`: sem leitura, com o motivo. */
export const attachmentInterpretSchema = z.object({
  status: z.enum(['ready', 'unavailable', 'failed']),
  cached: z.boolean(),
  code: z.string().nullable(),
  reason: z.string().nullable(),
  insight: insightSchema.nullable()
});
export type AttachmentInterpretResult = z.infer<typeof attachmentInterpretSchema>;
