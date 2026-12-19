import type { RunItem } from '@/shared/schema';

const MINUTE = 60_000;
const HOUR = 60 * MINUTE;
const DAY = 24 * HOUR;

/** Anda agora: o tempo decorrido faz sentido. Esperar aprovação não é andar, e uma execução interrompida parou. */
export const isRunningRun = (run: Pick<RunItem, 'state' | 'interrupted'>): boolean =>
  !run.interrupted && (run.state === 'running' || run.state === 'validating');

const toMs = (iso: string): number | null => {
  const ms = Date.parse(iso);
  return Number.isNaN(ms) ? null : ms;
};

/** Do início ao fim; em andamento, do início até `now`; sem os dois marcos, nulo (nunca um valor inventado). */
export function runDurationMs(
  run: Pick<RunItem, 'startedAt' | 'finishedAt' | 'state' | 'interrupted'>,
  now: number
): number | null {
  const start = toMs(run.startedAt);
  if (start === null) return null;
  if (run.finishedAt !== null) {
    const end = toMs(run.finishedAt);
    return end === null ? null : Math.max(0, end - start);
  }
  return isRunningRun(run) ? Math.max(0, now - start) : null;
}

const pad = (value: number) => String(value).padStart(2, '0');

export function formatDuration(ms: number): string {
  const seconds = Math.floor(ms / 1000);
  if (seconds < 1) return 'menos de 1 s';
  if (seconds < 60) return `${seconds} s`;
  const minutes = Math.floor(seconds / 60);
  if (minutes < 60) return `${minutes} min ${pad(seconds % 60)} s`;
  return `${Math.floor(minutes / 60)} h ${pad(minutes % 60)} min`;
}

/** Até uma semana, "há 5 minutos" ou "ontem"; depois, a data. Um instante no futuro (relógio diferente) vira "agora". */
export function formatRelativeWhen(iso: string, now: number, locale = 'pt-BR'): string {
  const ms = toMs(iso);
  if (ms === null) return iso;
  const age = now - ms;
  if (age < 45_000) return 'agora';
  const rtf = new Intl.RelativeTimeFormat(locale, { numeric: 'auto' });
  if (age < HOUR) return rtf.format(-Math.round(age / MINUTE), 'minute');
  if (age < DAY) return rtf.format(-Math.floor(age / HOUR), 'hour');
  if (age < 7 * DAY) return rtf.format(-Math.floor(age / DAY), 'day');
  return new Intl.DateTimeFormat(locale, { day: '2-digit', month: '2-digit', year: 'numeric' }).format(ms);
}

/** Texto da célula quando o motor não trouxe o dado: nunca um número ou tempo inventado. */
export const NO_DATA = 'Sem dado';

export const formatTokens = (tokens: number | null, locale = 'pt-BR'): string =>
  tokens === null ? NO_DATA : tokens.toLocaleString(locale);

export const startOfToday = (now: number): number => {
  const date = new Date(now);
  date.setHours(0, 0, 0, 0);
  return date.getTime();
};
