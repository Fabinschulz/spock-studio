import type { FollowedCycle } from '@/features/engineering-cycle';
import type { TaskRequestDraft } from '@/features/engineering-request';
import { z } from 'zod';

import type { SlotSpec } from './stored-slot';

const HOUR = 60 * 60 * 1000;
const DAY = 24 * HOUR;

/** Chaves e textos de tamanho absurdo não vêm do Spock: quem os guardou foi outra coisa, e a Home os ignora. */
const KEY_MAX = 200;
const TEXT_MAX = 20_000;

const cycleSchema = z.object({
  targets: z
    .array(z.object({ key: z.string().min(1).max(KEY_MAX), blockedBy: z.string().max(TEXT_MAX).nullable() }))
    .min(1)
    .max(100),
  active: z.string().min(1).max(KEY_MAX),
  runId: z.string().min(1).max(KEY_MAX).optional()
});

function parseFollowedCycle(raw: unknown): FollowedCycle | null {
  const parsed = cycleSchema.safeParse(raw);
  if (!parsed.success) return null;
  const { targets, active, runId } = parsed.data;
  // Uma tarefa aberta que não está no plano não tem o que mostrar: o acompanhamento guardado é descartado inteiro.
  if (!targets.some((target) => target.key === active)) return null;
  return { targets, active, ...(runId ? { runId } : {}) };
}

const requestSchema = z.object({
  goal: z.string().min(1).max(TEXT_MAX),
  taskType: z.string().max(KEY_MAX).optional(),
  bootId: z.string().max(KEY_MAX).optional()
});

function parseTaskRequest(raw: unknown): TaskRequestDraft | null {
  const parsed = requestSchema.safeParse(raw);
  if (!parsed.success) return null;
  const { goal, taskType, bootId } = parsed.data;
  return { goal, ...(taskType ? { taskType } : {}), ...(bootId ? { bootId } : {}) };
}

/** Passado isto o ciclo que a pessoa acompanhava já não é "o que ela estava vendo": ela reabre pela lista de tarefas. */
export const CYCLE_TTL_MS = 3 * DAY;
/** O pedido de uma tarefa é escrito na hora e some se a pessoa não o inicia no mesmo dia. */
export const TASK_REQUEST_TTL_MS = DAY;
export const DRAFT_TTL_MS = DAY;
/** O quanto o Spock lembra que a pessoa fechou o acompanhamento de uma tarefa, para não reabri-la sozinho. */
export const CLOSED_CYCLE_TTL_MS = 7 * DAY;

export const followedCycleSlot: SlotSpec<FollowedCycle> = {
  namespace: 'cycle',
  ttlMs: CYCLE_TTL_MS,
  parse: parseFollowedCycle
};

export const taskRequestSlot: SlotSpec<TaskRequestDraft> = {
  namespace: 'task-request',
  ttlMs: TASK_REQUEST_TTL_MS,
  parse: parseTaskRequest
};

/** O texto que a pessoa escreveu no campo e não enviou. */
export const draftSlot: SlotSpec<string> = {
  namespace: 'draft',
  ttlMs: DRAFT_TTL_MS,
  parse: (raw) => (typeof raw === 'string' && raw.trim() !== '' && raw.length <= TEXT_MAX ? raw : null)
};

/** A conversa a que o ciclo e o pedido da tarefa pertencem: os dois só aparecem nela. */
export const cycleOwnerSlot: SlotSpec<string> = {
  namespace: 'cycle-owner',
  ttlMs: CYCLE_TTL_MS,
  parse: (raw) => (typeof raw === 'string' && raw !== '' && raw.length <= KEY_MAX ? raw : null)
};

const closedSchema = z.record(z.string().min(1).max(KEY_MAX), z.number().finite());

/** Quando a pessoa fechou o acompanhamento de cada tarefa (chave → instante). Entradas vencidas saem ao ler. */
export type ClosedCycles = Readonly<Record<string, number>>;

export const closedCyclesSlot: SlotSpec<ClosedCycles> = {
  namespace: 'cycle-closed',
  ttlMs: CLOSED_CYCLE_TTL_MS,
  parse: (raw) => {
    const parsed = closedSchema.safeParse(raw);
    if (!parsed.success) return null;
    const now = Date.now();
    const alive = Object.entries(parsed.data).filter(([, at]) => now - at < CLOSED_CYCLE_TTL_MS);
    return Object.fromEntries(alive);
  }
};
