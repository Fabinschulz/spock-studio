import type { BootRecord } from '@/shared/schema';

/** Por que o pedido parou: falta ligar um serviço ao projeto ou configurar um modelo de IA. */
export type AwaitingBlocker = 'integration' | 'model';

/**
 * Um pedido que o Spock entendeu mas não pôde seguir porque falta uma conexão. Guarda só o necessário para refazê-lo
 * quando a conexão existir: o texto que a pessoa escreveu e a atividade que o motor reconheceu.
 */
export interface AwaitingRequest {
  text: string;
  capabilityId: string;
  /** O registro do Boot que parou: o cartão na tela só fala de espera enquanto for este. */
  bootId: string;
  blocker: AwaitingBlocker;
  since: number;
}

/** Passado esse tempo o pedido deixa de ser retomado sozinho: a pessoa já mudou de assunto. */
export const AWAITING_TTL_MS = 24 * 60 * 60 * 1000;

const STORAGE_KEY = 'spock.home.awaiting';
const startedAt = Date.now();

/** A espera de agora é retomada sozinha; uma que veio de antes de abrir o aplicativo espera a pessoa pedir. */
export function resumesByItself(request: AwaitingRequest): boolean {
  return request.since >= startedAt;
}

function blockerOf(route: string | null | undefined): AwaitingBlocker | null {
  if (!route) return null;
  if (route.startsWith('/integracoes')) return 'integration';
  if (route.startsWith('/conexoes/modelos') || route.startsWith('/configuracoes/ia')) return 'model';
  return null;
}

/**
 * `null` quando o resultado não é uma espera por conexão: faltou permissão, o pedido já foi atendido ou o motor não
 * reconheceu uma atividade (sem ela não há como saber quando a conexão resolve o pedido).
 */
export function awaitingFromRecord(record: BootRecord, text: string, now = Date.now()): AwaitingRequest | null {
  const result = record.result;
  const capabilityId = record.intent?.capabilityId ?? null;
  const request = text.trim();
  if (!result || result.outcome !== 'needsInput' || !capabilityId || request === '') return null;
  const blocker = blockerOf(result.route);
  return blocker ? { text: request, capabilityId, bootId: record.id, blocker, since: now } : null;
}

function isAwaiting(value: unknown): value is AwaitingRequest {
  if (typeof value !== 'object' || value === null) return false;
  const item = value as Record<string, unknown>;
  return (
    typeof item.text === 'string' &&
    typeof item.capabilityId === 'string' &&
    typeof item.bootId === 'string' &&
    (item.blocker === 'integration' || item.blocker === 'model') &&
    typeof item.since === 'number'
  );
}

function readAll(storage: Storage): Record<string, unknown> {
  try {
    const parsed: unknown = JSON.parse(storage.getItem(STORAGE_KEY) ?? '{}');
    return typeof parsed === 'object' && parsed !== null && !Array.isArray(parsed)
      ? (parsed as Record<string, unknown>)
      : {};
  } catch {
    return {};
  }
}

function defaultStorage(): Storage | null {
  try {
    return typeof localStorage === 'undefined' ? null : localStorage;
  } catch {
    return null;
  }
}

/** O pedido que ficou esperando neste projeto antes de o aplicativo fechar, se ainda vale. */
export function loadAwaiting(
  projectId: string,
  now = Date.now(),
  storage: Storage | null = defaultStorage()
): AwaitingRequest | null {
  if (!storage) return null;
  const stored = readAll(storage)[projectId];
  return isAwaiting(stored) && now - stored.since < AWAITING_TTL_MS ? stored : null;
}

/** Guardar é um favor: sem armazenamento a espera vale só até fechar o aplicativo, e a conversa segue igual. */
export function saveAwaiting(
  projectId: string,
  value: AwaitingRequest | null,
  storage: Storage | null = defaultStorage()
): void {
  if (!storage) return;
  try {
    const all = readAll(storage);
    if (value) all[projectId] = value;
    else delete all[projectId];
    storage.setItem(STORAGE_KEY, JSON.stringify(all));
  } catch {
    // Sem espaço ou bloqueado: a espera segue só em memória.
  }
}
