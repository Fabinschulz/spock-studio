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
