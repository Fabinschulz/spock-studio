import { z } from 'zod';

// A pré-checagem de uma execução (`integration.preflight`): o que está pronto, o que falta e como resolver, só lido no provedor. Os
// textos (motivo, conserto) vêm prontos do motor, escritos por ele; nenhum texto do provedor passa por aqui.

export const preflightPurposeSchema = z.enum(['read_tasks', 'implement', 'deliver_pr', 'qa']);
export type PreflightPurpose = z.infer<typeof preflightPurposeSchema>;

/** `not_verified`: não deu para provar sem escrever, sem credencial ou no tempo. Nunca impede. */
export const preflightStatusSchema = z.enum(['ok', 'missing', 'not_verified', 'not_applicable']);
export type PreflightStatus = z.infer<typeof preflightStatusSchema>;

/** Onde resolver: Serviços, Agentes, Modelos ou o Harness do projeto. */
export const preflightTargetSchema = z.enum(['connections', 'agents', 'models', 'harness']);
export type PreflightTarget = z.infer<typeof preflightTargetSchema>;

export const preflightCapabilitySchema = z.object({
  id: z.string(),
  group: z.string(),
  label: z.string(),
  status: preflightStatusSchema,
  /** A falta dela impede o propósito pedido; as outras só avisam. */
  required: z.boolean(),
  reason: z.object({ code: z.string(), message: z.string() }).nullable(),
  fix: z.string().nullable(),
  target: preflightTargetSchema.nullable(),
  /** Um limite do que foi conferido, dito mesmo quando o resultado é bom. */
  note: z.string().nullable()
});
export type PreflightCapability = z.infer<typeof preflightCapabilitySchema>;

export const preflightReportSchema = z.object({
  projectId: z.string(),
  purposes: z.array(preflightPurposeSchema),
  checkedAt: z.string(),
  /** O orçamento de tempo acabou antes de tudo ser conferido. */
  partial: z.boolean(),
  canProceed: z.boolean(),
  summary: z.object({ ok: z.number(), missing: z.number(), notVerified: z.number(), notApplicable: z.number() }),
  blocking: z.array(z.string()),
  capabilities: z.array(preflightCapabilitySchema),
  limitations: z.array(z.string())
});
export type PreflightReport = z.infer<typeof preflightReportSchema>;

export const preflightResultSchema = z.object({ preflight: preflightReportSchema });
