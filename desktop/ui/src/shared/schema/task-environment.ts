import { z } from 'zod';

/**
 * O ambiente isolado de uma tarefa: a worktree que o Spock criou na pasta de dados dele, não dentro do projeto. `ready`: a
 * worktree existe e o git a conhece nesta branch; `absent`: não há nada. `created` só é verdadeiro na chamada que criou.
 */
export const taskEnvironmentSchema = z.object({
  projectId: z.string(),
  branch: z.string(),
  state: z.enum(['ready', 'absent']),
  /** A branch ou a referência de que a worktree partiu; nulo se o registro local se perdeu. */
  base: z.string().nullable(),
  worktreePath: z.string().nullable(),
  /** O pedido ao agente guardado ao lado da worktree. */
  briefPath: z.string().nullable(),
  created: z.boolean(),
  preparedAt: z.string().nullable()
});

export const taskEnvironmentResultSchema = z.object({ environment: taskEnvironmentSchema });

export type TaskEnvironment = z.infer<typeof taskEnvironmentSchema>;

/**
 * O harness que o projeto já tem, lido do disco pelo motor (instruções para o agente, skills, agentes, regras, gates, ciclo de
 * especificação). `configured`: instruções e mais alguma peça; `minimal`: só o arquivo de instruções ou peças soltas; `absent`:
 * nada. Os `gates` são caminhos: o motor não adivinha o comando de cada um.
 */
export const projectHarnessSchema = z.object({
  projectId: z.string(),
  state: z.enum(['configured', 'minimal', 'absent']),
  instructions: z.array(z.string()),
  skills: z.array(z.string()),
  agents: z.array(z.string()),
  rules: z.array(z.string()),
  gates: z.array(z.string()),
  hooks: z.boolean(),
  specCycle: z.boolean(),
  managedBySpock: z.boolean()
});

export const projectHarnessResultSchema = z.object({ harness: projectHarnessSchema });

export type ProjectHarness = z.infer<typeof projectHarnessSchema>;
