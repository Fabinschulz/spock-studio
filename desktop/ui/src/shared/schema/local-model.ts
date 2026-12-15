import { z } from 'zod';

const localEngineSchema = z.object({
  id: z.string(),
  name: z.string(),
  /** Falso quando o motor não responde na máquina: nada é baixado até ele voltar. */
  available: z.boolean(),
  downloadUrl: z.string()
});

const localPullSchema = z.object({
  completed: z.number().int(),
  total: z.number().int(),
  status: z.string()
});

/**
 * Um modelo do catálogo fechado. `category`: coding ou general. `fit` é o quanto cabe na memória desta máquina: fits,
 * tight, too-large ou unknown. `state`: available, downloading, installed ou active (o que o Spock usa nas conversas).
 */
export const localModelSchema = z.object({
  ref: z.string(),
  name: z.string(),
  category: z.string(),
  description: z.string(),
  sizeBytes: z.number().int(),
  ramGb: z.number().int(),
  fit: z.string(),
  recommended: z.boolean(),
  state: z.string(),
  pull: localPullSchema.nullable(),
  /** Por que o último download falhou, até a próxima tentativa. */
  error: z.string().nullable()
});

const localAiProfileOptionSchema = z.object({
  id: z.string(),
  label: z.string(),
  idleSeconds: z.number().int()
});

const localAiSchema = z.object({
  profile: z.string(),
  label: z.string(),
  idleSeconds: z.number().int(),
  profiles: z.array(localAiProfileOptionSchema)
});

export const localModelsStatusSchema = z.object({
  /** Zero quando a leitura da máquina falhou. */
  totalMemoryBytes: z.number().int(),
  freeDiskBytes: z.number().int(),
  engine: localEngineSchema,
  models: z.array(localModelSchema),
  active: z.string().nullable(),
  /** Hub local (unload idle); só com motor embutido. */
  ai: localAiSchema.nullable().optional()
});

export type LocalModel = z.infer<typeof localModelSchema>;
export type LocalModelsStatus = z.infer<typeof localModelsStatusSchema>;
