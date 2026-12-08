import { z } from 'zod';

/**
 * Medição da busca contra o gabarito do projeto (`search.evals.*`). O gabarito é um arquivo do repositório do projeto, que o
 * motor só lê; cada medição fica na pasta de dados, sem o texto das perguntas e sem corpo de trecho. As médias vão de 0 a 1
 * e são das perguntas. Estado e tipo são string no motor: um valor que a tela ainda não conhece aparece como veio.
 */

const count = z.number().int().nonnegative();
const unit = z.number().min(0).max(1);

export const searchEvalCaseSchema = z.object({
  id: z.string(),
  type: z.string(),
  question: z.string(),
  expect: z.array(z.string()),
  reject: z.array(z.string())
});

export const searchEvalDatasetSchema = z.object({
  path: z.string(),
  // missing, invalid ou valid.
  state: z.string(),
  // Nulo sem arquivo. Duas medições só se comparam com o mesmo.
  hash: z.string().nullable(),
  projectName: z.string().nullable(),
  questions: count,
  // Só quando o arquivo passou em tudo.
  cases: z.array(searchEvalCaseSchema),
  // Até 50; `problemsTotal` diz quantos são.
  problems: z.array(z.string()),
  problemsTotal: count,
  limits: z.object({ questions: count, questionLength: count, bytes: count }),
  schema: z.string(),
  types: z.array(z.string())
});

const searchEvalAtKSchema = z.object({
  k: count,
  found: count,
  recall: unit,
  hit: z.boolean(),
  precision: unit,
  ndcg: unit
});

export const searchEvalQuestionSchema = z.object({
  id: z.string(),
  type: z.string(),
  // Posição 0: o arquivo esperado não apareceu.
  expect: z.array(z.object({ path: z.string(), position: count })),
  // Os documentos distintos entregues, na ordem: é a lista em que as posições são contadas.
  documents: z.array(z.string()),
  firstPosition: count,
  reciprocalRank: unit,
  at: z.array(searchEvalAtKSchema),
  leaks: z.array(z.string()),
  retrieved: count,
  withheld: count
});

const searchEvalSummaryAtKSchema = z.object({
  k: count,
  recall: unit,
  // A soma do Recall@K das perguntas: o numerador da média.
  recallSum: z.number().nonnegative(),
  // Arquivos esperados achados até K, somando todas as perguntas. É outra conta, não o numerador da média.
  expectedFound: count,
  hitRate: unit,
  hits: count,
  precision: unit,
  ndcg: unit
});

export const searchEvalSummarySchema = z.object({
  questions: count,
  expected: count,
  mrr: unit,
  reciprocalSum: z.number().nonnegative(),
  answered: count,
  at: z.array(searchEvalSummaryAtKSchema),
  leaks: count,
  empty: count
});

const runFields = {
  id: z.string(),
  measuredAt: z.string(),
  projectId: z.string(),
  datasetPath: z.string(),
  datasetHash: z.string(),
  datasetName: z.string().nullable(),
  // Nulo quando o motor não soube dizer a geração do índice.
  indexGeneration: z.string().nullable(),
  limit: count,
  stacks: z.array(z.string()),
  durationMs: z.number().nonnegative(),
  summary: searchEvalSummarySchema,
  ks: z.array(count),
  leakDepth: count
};

export const searchEvalRunSummarySchema = z.object(runFields);
export const searchEvalRunSchema = z.object({ ...runFields, questions: z.array(searchEvalQuestionSchema) });

export const searchEvalDatasetResultSchema = z.object({ dataset: searchEvalDatasetSchema });
export const searchEvalRunResultSchema = z.object({ run: searchEvalRunSchema });
export const searchEvalRunListSchema = z.object({ runs: z.array(searchEvalRunSummarySchema), retention: count });

export type SearchEvalCase = z.infer<typeof searchEvalCaseSchema>;
export type SearchEvalDataset = z.infer<typeof searchEvalDatasetSchema>;
export type SearchEvalQuestion = z.infer<typeof searchEvalQuestionSchema>;
export type SearchEvalSummary = z.infer<typeof searchEvalSummarySchema>;
export type SearchEvalRunSummary = z.infer<typeof searchEvalRunSummarySchema>;
export type SearchEvalRun = z.infer<typeof searchEvalRunSchema>;
