import { z } from 'zod';

/**
 * O recorte do projeto para uma tarefa (`context.taskContext`): o pacote de desenvolvimento com a chave do ticket como foco, os trechos que o
 * índice trouxe e o que o mapa estrutural diz de quem usa e testa os arquivos deles. Vai dentro do pedido ao agente. Sem modelo: o mesmo índice
 * e o mesmo orçamento dão o mesmo recorte.
 */

export const taskEvidenceSchema = z.object({
  path: z.string(),
  line: z.number().int(),
  heading: z.string().nullable(),
  excerpt: z.string(),
  stale: z.boolean()
});

/** `kind`: uses, imports, tests ou mention (a busca achou o nome, sem prova de uso). `of` é o arquivo da evidência a que o dependente se liga. */
export const taskDependentSchema = z.object({
  path: z.string(),
  kind: z.string(),
  line: z.number().int().nullable(),
  of: z.string()
});

export const taskContextOmissionSchema = z.object({
  section: z.string(),
  ref: z.string(),
  code: z.string(),
  reason: z.string()
});

export const taskContextSchema = z.object({
  projectId: z.string(),
  taskKey: z.string().nullable(),
  runId: z.string().nullable(),
  role: z.string(),
  contextVersion: z.string(),
  budgetTokens: z.number().int(),
  usedTokens: z.number().int(),
  ticketFound: z.boolean(),
  evidence: z.array(taskEvidenceSchema),
  dependents: z.array(taskDependentSchema),
  tests: z.array(taskDependentSchema),
  impactChecked: z.boolean(),
  omittedCount: z.number().int(),
  omitted: z.array(taskContextOmissionSchema),
  limitations: z.array(z.string())
});

export type TaskContext = z.infer<typeof taskContextSchema>;
export type TaskEvidence = z.infer<typeof taskEvidenceSchema>;
export type TaskDependent = z.infer<typeof taskDependentSchema>;
