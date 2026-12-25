import { z } from 'zod';

/**
 * Os nove estados de paridade de uma capacidade do legado. "Implementado, não validado" não é um décimo estado: é
 * `implemented` com a validação `not_validated` ao lado.
 */
export const PARITY_STATES = [
  'implemented',
  'partial',
  'not_implemented',
  'different_behavior',
  'replaced',
  'dependency_not_migrated',
  'rule_not_identified',
  'needs_human_validation',
  'not_applicable'
] as const;

export const parityStateSchema = z.enum(PARITY_STATES);
export const parityValidationSchema = z.enum(['validated', 'not_validated']);
/** A classe de evidência que sustenta o estado; `none` quando a capacidade não tem correspondência nenhuma. */
export const paritySustainedBySchema = z.enum([
  'behavior',
  'contract',
  'data',
  'structure',
  'text',
  'declaration',
  'rule',
  'none'
]);
export const parityVerdictSchema = z.enum(['confirm', 'refuse', 'replaced', 'not_applicable']);
export const parityDeclarationEffectSchema = z.enum(['applied', 'idle', 'overridden', 'orphaned']);
const parityRoleSchema = z.enum(['legacy', 'modern']);

export const parityCapabilitySchema = z.object({
  id: z.string(),
  kind: z.string(),
  method: z.string().nullable(),
  path: z.string().nullable(),
  route: z.string().nullable()
});

const parityCallSchema = z.object({ method: z.string(), host: z.string().nullable(), path: z.string() });

const parityEvidenceSchema = z.object({
  kind: z.string(),
  finding: z.string(),
  confidence: z.string(),
  count: z.number(),
  verbUnknown: z.number(),
  legacy: z.string().nullable(),
  modern: z.string().nullable(),
  tokens: z.array(z.string()),
  calls: z.array(parityCallSchema),
  omitted: z.number()
});

const parityObservedSchema = z.object({ passed: z.number(), failed: z.number() });

const parityCounterpartSchema = z.object({
  modern: parityCapabilitySchema,
  /** O id da correspondência do casamento; nulo no par que só a pessoa apontou. */
  correspondence: z.string().nullable(),
  kind: z.string(),
  /** `sustains` (casada e não recusada, ou confirmada pela pessoa), `open` ou `refused`. */
  role: z.enum(['sustains', 'open', 'refused']),
  confidence: z.string(),
  basis: z.array(z.string()),
  declaration: z.string().nullable(),
  verdict: parityVerdictSchema.nullable(),
  observed: parityObservedSchema.nullable(),
  for: z.array(parityEvidenceSchema),
  against: z.array(parityEvidenceSchema),
  notCompared: z.array(z.string())
});

const parityStateItemSchema = z.object({
  capability: parityCapabilitySchema,
  state: parityStateSchema,
  /** Só nos estados que afirmam presença no destino (implementado, parcial, substituído); nulo nos outros. */
  validation: parityValidationSchema.nullable(),
  /** A linha da tabela de decisão que decidiu o estado. */
  reason: z.string(),
  /** A menor classe; nula só quando a capacidade não tem correspondência nenhuma. */
  confidence: z.string().nullable(),
  sustainedBy: paritySustainedBySchema,
  /** A declaração da pessoa contradiz a evidência, que continua listada. */
  contested: z.boolean(),
  declaration: z.string().nullable(),
  observed: parityObservedSchema,
  counterparts: z.array(parityCounterpartSchema),
  /** As chamadas do legado que nenhum par que sustenta cobre. */
  missing: z.object({ calls: z.array(parityCallSchema), truncated: z.boolean() }),
  dependencies: z.array(z.object({ kind: z.string(), name: z.string(), confidence: z.string() })),
  rules: z.array(z.string())
});

const parityCountSchema = z.object({ name: z.string(), count: z.number() });

/** Contagens de capacidades do legado. Não há total "migrado" nem percentual. */
const paritySummarySchema = z.object({
  capabilities: z.number(),
  byState: z.array(
    z.object({ state: parityStateSchema, total: z.number(), validated: z.number(), notValidated: z.number() })
  ),
  byEvidence: z.array(parityCountSchema),
  byConfidence: z.array(parityCountSchema),
  contested: z.number(),
  declarations: z.object({
    received: z.number(),
    applied: z.number(),
    idle: z.number(),
    overridden: z.number(),
    orphaned: z.number()
  }),
  modernOnly: z.number()
});

const paritySideSchema = z.object({
  projectId: z.string(),
  index: z.string(),
  graphRevision: z.number().nullable(),
  schemaVersion: z.number().nullable(),
  files: z.number()
});

const parityReportSchema = z.object({
  pairId: z.string(),
  /** Falso quando o runtime de IA não respondeu: os estados ficam desconhecidos e a limitação diz o motivo. */
  answered: z.boolean(),
  generatedAt: z.string().nullable(),
  legacy: paritySideSchema,
  modern: paritySideSchema,
  space: z.object({
    state: z.string(),
    change: z.string(),
    createdAt: z.string().nullable(),
    recordedLegacy: z.number().nullable(),
    recordedModern: z.number().nullable(),
    staleChecked: z.boolean(),
    staleSides: z.array(z.string()),
    exists: z.boolean(),
    valid: z.boolean()
  }),
  matching: z.object({
    state: z.string(),
    change: z.string(),
    computedAt: z.string().nullable(),
    rules: z.number(),
    valid: z.boolean()
  }),
  /** A versão da tabela de decisão de quem respondeu. */
  rules: z.number(),
  /** Nulo quando o casamento não vale para a revisão atual: nada foi classificado. */
  summary: paritySummarySchema.nullable(),
  items: z.array(parityStateItemSchema),
  modernOnly: z.array(parityCapabilitySchema),
  /** O que cada declaração em vigor fez nesta leitura; a órfã diz o lado cuja capacidade sumiu. */
  declarations: z.array(
    z.object({ id: z.string(), effect: parityDeclarationEffectSchema, missing: z.array(parityRoleSchema) })
  ),
  cut: z.object({ limit: z.number(), items: z.number(), modernOnly: z.number() }),
  blindSpots: z.array(z.object({ kind: z.string(), detail: z.string(), where: z.string().nullable() })),
  limitations: z.array(z.object({ code: z.string(), message: z.string(), side: z.string().nullable() }))
});

/** Uma declaração da pessoa. Não se altera: declarar de novo o mesmo assunto grava outra, que aponta para esta. */
const parityDeclarationSchema = z.object({
  id: z.string(),
  sequence: z.number(),
  verdict: parityVerdictSchema,
  legacyCapabilityId: z.string(),
  modernCapabilityId: z.string().nullable(),
  reason: z.string().nullable(),
  author: z.string(),
  declaredAt: z.string(),
  supersedes: z.string().nullable(),
  supersededBy: z.string().nullable(),
  inForce: z.boolean()
});

/** Resposta de modernization.parity.get e de modernization.parity.compute. */
export const modernizationParitySchema = z.object({
  parity: parityReportSchema,
  /** Todas as declarações guardadas, da mais nova para a mais antiga. */
  declarations: z.array(parityDeclarationSchema)
});

/** Resposta de modernization.parity.declare: os estados depois da declaração, o id criado e se o motivo foi redigido. */
export const modernizationParityDeclareSchema = modernizationParitySchema.extend({
  declarationId: z.string(),
  redacted: z.boolean()
});

const pairProjectSchema = z.object({
  projectId: z.string(),
  displayName: z.string(),
  /** Falso quando o projeto saiu das pastas autorizadas depois de o par existir: o par continua listado, mas nada dele é lido. */
  authorized: z.boolean()
});

/** O par de modernização: um projeto legado e o projeto moderno que o substitui. Só a pessoa cria e remove. */
const modernizationPairSchema = z.object({
  id: z.string(),
  legacy: pairProjectSchema,
  modern: pairProjectSchema,
  createdAt: z.string()
});

/** Resposta de modernization.pair.list: os pares e os projetos autorizados, de onde a pessoa escolhe os dois lados de um par novo. */
export const modernizationPairListSchema = z.object({
  pairs: z.array(modernizationPairSchema),
  projects: z.array(z.object({ projectId: z.string(), displayName: z.string() }))
});

/** Resposta de modernization.pair.create. */
export const modernizationPairCreateSchema = z.object({ pair: modernizationPairSchema });

/** Resposta de modernization.pair.remove: o par sai mesmo quando o espaço de comparação não pôde ser apagado, e o motivo vem dito. */
export const modernizationPairRemoveSchema = z.object({
  removal: z.object({
    pairId: z.string(),
    spaceDropped: z.boolean(),
    limitations: z.array(z.object({ code: z.string(), message: z.string(), side: z.string().nullable() }))
  })
});

export type ParityState = z.infer<typeof parityStateSchema>;
export type ParityValidation = z.infer<typeof parityValidationSchema>;
export type ParitySustainedBy = z.infer<typeof paritySustainedBySchema>;
export type ParityVerdict = z.infer<typeof parityVerdictSchema>;
export type ParityStateItem = z.infer<typeof parityStateItemSchema>;
export type ParityCapability = z.infer<typeof parityCapabilitySchema>;
export type ParityCounterpart = z.infer<typeof parityCounterpartSchema>;
export type ParityEvidence = z.infer<typeof parityEvidenceSchema>;
export type ParityReport = z.infer<typeof parityReportSchema>;
export type ParitySummary = z.infer<typeof paritySummarySchema>;
export type ParityDeclaration = z.infer<typeof parityDeclarationSchema>;
export type ModernizationParity = z.infer<typeof modernizationParitySchema>;
export type ModernizationParityDeclared = z.infer<typeof modernizationParityDeclareSchema>;
export type ModernizationPair = z.infer<typeof modernizationPairSchema>;
export type ModernizationPairList = z.infer<typeof modernizationPairListSchema>;
