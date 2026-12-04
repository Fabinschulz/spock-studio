import { z } from 'zod';

export const routineTriggerSchema = z.enum(['manual', 'interval', 'event']);
export const routineEventKindSchema = z.enum([
  'sync.finished',
  'iac.drift.found',
  'run.failed',
  'run.completed'
]);
export const routineFailurePolicySchema = z.enum(['stop', 'continue', 'retry']);

export const routineStepSchema = z.object({
  id: z.string(),
  capabilityId: z.string(),
  input: z.record(z.string(), z.unknown()).default({}),
  onFailure: routineFailurePolicySchema.default('stop'),
  retryLimit: z.number().int().min(0).max(2).default(0)
});

export const routineSchema = z.object({
  id: z.string(),
  projectId: z.string(),
  name: z.string(),
  description: z.string(),
  trigger: routineTriggerSchema,
  intervalHours: z.number().int().positive().nullable().optional(),
  eventKind: routineEventKindSchema.nullable().optional(),
  enabled: z.boolean(),
  version: z.number().int().positive(),
  steps: z.array(routineStepSchema),
  createdAt: z.string(),
  updatedAt: z.string(),
  lastTriggeredAt: z.string().nullable().optional()
});

export const routineListSchema = z.object({
  routines: z.array(routineSchema)
});

export const routineGetSchema = z.object({
  routine: routineSchema
});

export const routineDeletedSchema = z.object({
  deleted: z.literal(true)
});

export const routineTemplateSchema = z.object({
  id: z.string(),
  name: z.string(),
  description: z.string(),
  steps: z.array(routineStepSchema)
});

export const routineTemplatesSchema = z.object({
  templates: z.array(routineTemplateSchema)
});

export const routineStepOptionSchema = z.object({
  capabilityId: z.string(),
  name: z.string(),
  description: z.string(),
  domain: z.string(),
  method: z.string(),
  operation: z.string()
});

export const routineStepCatalogSchema = z.object({
  steps: z.array(routineStepOptionSchema)
});

export const notificationPreferencesSchema = z.object({
  approval: z.boolean(),
  routineFailed: z.boolean(),
  syncFinished: z.boolean()
});

export const updatePreferencesSchema = z.object({
  autoCheck: z.boolean(),
  intervalHours: z.number().int().positive(),
  intervals: z.array(z.number().int().positive()).optional()
});

export type Routine = z.infer<typeof routineSchema>;
export type RoutineStep = z.infer<typeof routineStepSchema>;
export type RoutineTemplate = z.infer<typeof routineTemplateSchema>;
export type RoutineStepOption = z.infer<typeof routineStepOptionSchema>;
export type NotificationPreferences = z.infer<typeof notificationPreferencesSchema>;
export type UpdatePreferences = z.infer<typeof updatePreferencesSchema>;
