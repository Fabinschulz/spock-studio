import { z } from 'zod';

import { blindSpotSchema, pathStrengthSchema } from './workflow';

/**
 * O recorte do projeto para uma tarefa (`context.taskContext`): o pacote de desenvolvimento com a chave do ticket como foco, os trechos que o
 * índice trouxe e o que o mapa estrutural diz de quem usa os arquivos deles (até dois saltos, com distância e força) e dos testes a rodar (`tests`, à
 * parte dos dependentes), com o corte, o que mudou depois da indexação e os pontos cegos. Vai dentro do pedido ao agente. Sem modelo: o mesmo índice
 * e o mesmo orçamento dão o mesmo recorte.
 */

export const taskEvidenceSchema = z.object({
  path: z.string(),
  line: z.number().int(),
  heading: z.string().nullable(),
  excerpt: z.string(),
  stale: z.boolean()
});

/**
 * `kind`: uses, imports, tests ou mention (a busca achou o nome, sem prova de uso). `of` é o arquivo da evidência a que o dependente se liga.
 * `distance` são os saltos até o arquivo da evidência (1 é dependente direto; nulo numa menção, que o mapa não ligou) e `strength` a faixa do caminho,
 * nunca uma probabilidade. Os dois são opcionais: o motor de antes não os mandava, e quem os lê sem eles segue lendo.
 */
export const taskDependentSchema = z.object({
  path: z.string(),
  kind: z.string(),
  line: z.number().int().nullable(),
  of: z.string(),
  distance: z.number().int().nullable().optional(),
  strength: pathStrengthSchema.optional()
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
  limitations: z.array(z.string()),
  /** Os saltos que a travessia do mapa seguiu; zero quando o mapa não foi consultado. */
  impactDepth: z.number().int().optional(),
  /** O que ficou fora das listas: `omitted` pelos tetos do motor, `dependents` e `tests` pelo limite do recorte. Zero é "nada cortado". */
  cut: z.object({ omitted: z.number().int(), dependents: z.number().int(), tests: z.number().int() }).optional(),
  /** `checked` falso é "o disco não foi conferido", não "nada mudou"; `files` mudaram depois da indexação. */
  stale: z.object({ checked: z.boolean(), files: z.array(z.string()) }).optional(),
  /** O que o mapa não enxerga; o motor o manda em toda resposta, e sem a resposta do mapa o ponto cego é o próprio motivo. */
  blindSpots: z.array(blindSpotSchema).optional()
});

export type TaskContext = z.infer<typeof taskContextSchema>;
