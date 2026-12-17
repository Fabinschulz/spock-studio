/**
 * Um pedaço do estado da conversa que sobrevive ao fechar o aplicativo: guardado por projeto no armazenamento local, com validade e
 * com o formato conferido ao ler. O que está guardado pode ter vindo de outra versão da tela, ter sido editado ou estar truncado:
 * ler nunca lança, e o que não confere vira "não há nada guardado".
 */
export interface SlotSpec<T> {
  /** Nome da chave no armazenamento (`spock.home.<namespace>`); cada pedaço do estado tem a sua. */
  namespace: string;
  /** Passado esse tempo o que foi guardado deixa de valer: a pessoa já mudou de assunto. */
  ttlMs: number;
  /** Confere o formato do que foi lido; `null` descarta. Recebe o valor como veio, sem confiar em nada. */
  parse: (raw: unknown) => T | null;
}

const PREFIX = 'spock.home.';
/** Um relógio adiantado não faz um valor valer para sempre: guardado "no futuro" além disto, é descartado. */
const CLOCK_SKEW_MS = 60 * 1000;

function defaultStorage(): Storage | null {
  try {
    return typeof localStorage === 'undefined' ? null : localStorage;
  } catch {
    return null;
  }
}

function readAll(storage: Storage, namespace: string): Record<string, unknown> {
  try {
    const parsed: unknown = JSON.parse(storage.getItem(PREFIX + namespace) ?? '{}');
    return typeof parsed === 'object' && parsed !== null && !Array.isArray(parsed)
      ? (parsed as Record<string, unknown>)
      : {};
  } catch {
    return {};
  }
}

/** O que ficou guardado neste projeto, se ainda vale e se o formato confere. */
export function loadSlot<T>(
  spec: SlotSpec<T>,
  projectId: string,
  now = Date.now(),
  storage: Storage | null = defaultStorage()
): T | null {
  if (!storage) return null;
  const entry = readAll(storage, spec.namespace)[projectId];
  if (typeof entry !== 'object' || entry === null) return null;
  const { savedAt, value } = entry as { savedAt?: unknown; value?: unknown };
  if (typeof savedAt !== 'number' || !Number.isFinite(savedAt)) return null;
  if (savedAt > now + CLOCK_SKEW_MS || now - savedAt >= spec.ttlMs) return null;
  try {
    return spec.parse(value);
  } catch {
    return null;
  }
}

/** Guardar é um favor: sem armazenamento (ou sem espaço) o estado vale só até fechar o aplicativo, e a conversa segue igual. */
export function saveSlot<T>(
  spec: SlotSpec<T>,
  projectId: string,
  value: T | null,
  now = Date.now(),
  storage: Storage | null = defaultStorage()
): void {
  if (!storage) return;
  try {
    const all = readAll(storage, spec.namespace);
    if (value === null) delete all[projectId];
    else all[projectId] = { savedAt: now, value };
    if (Object.keys(all).length === 0) storage.removeItem(PREFIX + spec.namespace);
    else storage.setItem(PREFIX + spec.namespace, JSON.stringify(all));
  } catch {
    // Sem espaço ou bloqueado: o estado segue só em memória.
  }
}
