import { z } from 'zod';

/** Como uma IDE inicia o servidor MCP do Spock: o executável do motor com `args`. `command` some se o motor não souber o próprio caminho. */
export const ideConnectionSchema = z.object({
  command: z.string().nullable(),
  args: z.array(z.string()),
  /** Repetido por projeto depois de `args`: a conexão passa a ler só esses. Ausente em motor anterior ao escopo. */
  projectArgument: z.string().optional(),
  /** O lançador spock (DD-6): quando existe, a IDE chama ele no lugar de `command`, que é o caminho do motor nesta máquina. */
  launcher: z.string().nullable().optional(),
  tools: z.array(z.object({ name: z.string(), title: z.string(), description: z.string() }))
});

export type IdeConnection = z.infer<typeof ideConnectionSchema>;

export const ideIdSchema = z.enum(['claude-code', 'cursor', 'codex']);

/** O que a IDE fez por último com o Spock: o gancho de sessão, o de cada pedido, uma ferramenta MCP ou um Boot. */
export const ideActivityKindSchema = z.enum(['session-hook', 'prompt-hook', 'mcp-tool', 'boot']);

export const ideContextStateSchema = z.enum(['current', 'stale', 'unknown']);

export const ideDiagnosticSchema = z.object({
  id: ideIdSchema,
  name: z.string(),
  configured: z.boolean(),
  lastActivityAt: z.string().nullable(),
  lastActivity: ideActivityKindSchema.nullable(),
  lastTool: z.string().nullable(),
  lastContextVersion: z.string().nullable(),
  contextState: ideContextStateSchema,
  denials: z.object({
    total: z.number().int(),
    lastAt: z.string().nullable(),
    lastCode: z.string().nullable(),
    byCode: z.array(z.object({ code: z.string(), count: z.number().int() }))
  }),
  /** `code` é o motivo estável (not-configured, files-outdated, context-stale, never-seen, recent-denials, no-prompt-hook); `message` é o texto do motor. */
  divergences: z.array(z.object({ code: z.string(), message: z.string() }))
});

/** C4: o que cada IDE fez com o Spock neste projeto, lido do registro de auditoria. Sempre as três IDEs, nesta ordem. */
export const ideDiagnosticsSchema = z.object({
  projectId: z.string(),
  contextVersion: z.string().nullable(),
  generatedAt: z.string(),
  ides: z.array(ideDiagnosticSchema),
  /** Atividade e recusas cujo nome de IDE não é nenhuma das três. */
  other: z.object({ activity: z.number().int(), denials: z.number().int() }),
  limitations: z.array(z.string())
});

export const ideDiagnosticsResponseSchema = z.object({ diagnostics: ideDiagnosticsSchema });

export type IdeDiagnostic = z.infer<typeof ideDiagnosticSchema>;
export type IdeDiagnostics = z.infer<typeof ideDiagnosticsSchema>;
