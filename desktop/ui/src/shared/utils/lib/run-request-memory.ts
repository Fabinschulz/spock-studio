import { z } from 'zod';

import { readPreference, writePreference } from './preference';

/**
 * O pedido que a pessoa escreveu e as opções que marcou, guardados só neste computador e ligados ao número da execução.
 *
 * O motor não guarda o texto do pedido (nem o diário, nem os relatórios), de propósito. Por isso a tela de Execução não
 * tinha como lembrar à pessoa o que ela pediu. Esta memória fica fora do motor e do que ele exporta, guarda só as últimas
 * execuções e, se o armazenamento do navegador faltar, simplesmente não lembra.
 */

const KEY = 'spock.run-requests.v1';
const KEEP = 30;
const MAX_GOAL = 4000;

export const rememberedRequestSchema = z.object({
  goal: z.string().min(1).max(MAX_GOAL),
  impact: z.boolean(),
  requiresApproval: z.boolean(),
  useModel: z.boolean(),
  taskType: z.string().max(60).optional()
});

export type RememberedRequest = z.infer<typeof rememberedRequestSchema>;

const storeSchema = z.array(z.object({ runId: z.string().min(1), request: rememberedRequestSchema }));

function load() {
  const raw = readPreference(KEY);
  if (!raw) return [];
  try {
    const parsed = storeSchema.safeParse(JSON.parse(raw));
    return parsed.success ? parsed.data : [];
  } catch {
    return [];
  }
}

export function rememberRunRequest(runId: string, request: RememberedRequest): void {
  const parsed = rememberedRequestSchema.safeParse(request);
  if (!parsed.success || runId.length === 0) return;
  const others = load().filter((entry) => entry.runId !== runId);
  writePreference(KEY, JSON.stringify([...others, { runId, request: parsed.data }].slice(-KEEP)));
}

export function recallRunRequest(runId: string): RememberedRequest | null {
  return load().find((entry) => entry.runId === runId)?.request ?? null;
}
