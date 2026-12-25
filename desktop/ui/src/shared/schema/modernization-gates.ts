import { z } from 'zod';

import { projectModernizationSchema } from './engineering';
import { parityStateSchema, parityValidationSchema } from './parity';

/** Os portões que um passo do plano precisa passar antes de ser concluído. */
export const MODERNIZATION_GATES = ['contract', 'behavior', 'checks', 'review'] as const;
export const modernizationGateIdSchema = z.enum(MODERNIZATION_GATES);
/** Só `passed` deixa concluir. `no_data` é "Sem dado" e nunca vale como aprovação. */
export const modernizationGateStatusSchema = z.enum(['passed', 'failed', 'no_data']);
/** Em que pé está o vínculo do passo com a funcionalidade que ele entrega. */
export const modernizationStepLinkSchema = z.enum([
  'linked',
  'unlinked',
  'pair_missing',
  'parity_unavailable',
  'capability_missing'
]);

const modernizationGateSchema = z.object({
  id: modernizationGateIdSchema,
  status: modernizationGateStatusSchema,
  /** O porquê do estado, em uma frase. */
  reason: z.string().min(1)
});

const stepCapabilitySchema = z.object({
  id: z.string(),
  kind: z.string(),
  method: z.string().nullable(),
  path: z.string().nullable(),
  route: z.string().nullable(),
  state: parityStateSchema,
  /** Só nos estados que afirmam presença no destino. */
  validation: parityValidationSchema.nullable()
});

const modernizationStepGatesSchema = z.object({
  stepId: z.string(),
  capabilityId: z.string().nullable(),
  link: modernizationStepLinkSchema,
  linkReason: z.string().nullable(),
  capability: stepCapabilitySchema.nullable(),
  /** Os quatro portões do passo com vínculo; vazia no passo sem vínculo. */
  gates: z.array(modernizationGateSchema),
  completable: z.boolean(),
  /** O que impede concluir agora; nulo quando dá para concluir. */
  blocked: z.string().nullable()
});

export const modernizationGateReportSchema = z.object({
  projectId: z.string(),
  pairId: z.string().nullable(),
  steps: z.array(modernizationStepGatesSchema),
  limitations: z.array(z.string())
});

/** A resposta de `modernization.gates`. */
export const modernizationGatesSchema = z.object({ gates: modernizationGateReportSchema });

/** A resposta de `modernization.complete`: o plano com o passo concluído e os portões lidos de novo. */
export const modernizationCompleteSchema = projectModernizationSchema.extend({ gates: modernizationGateReportSchema });

export type ModernizationGateId = z.infer<typeof modernizationGateIdSchema>;
export type ModernizationGateStatus = z.infer<typeof modernizationGateStatusSchema>;
export type ModernizationStepLink = z.infer<typeof modernizationStepLinkSchema>;
export type ModernizationGate = z.infer<typeof modernizationGateSchema>;
export type ModernizationStepGates = z.infer<typeof modernizationStepGatesSchema>;
export type ModernizationGateReport = z.infer<typeof modernizationGateReportSchema>;
export type ModernizationCompleted = z.infer<typeof modernizationCompleteSchema>;
