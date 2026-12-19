/** Hora e duração dos eventos da execução. Só formata o que o motor registrou em `at`; nunca estima. */

const clockFormats = new Map<string, Intl.DateTimeFormat>();
const instantFormats = new Map<string, Intl.DateTimeFormat>();

function formatter(
  cache: Map<string, Intl.DateTimeFormat>,
  timeZone: string | undefined,
  options: Intl.DateTimeFormatOptions
): Intl.DateTimeFormat {
  const key = timeZone ?? '';
  let found = cache.get(key);
  if (!found) {
    found = new Intl.DateTimeFormat('pt-BR', { ...options, timeZone });
    cache.set(key, found);
  }
  return found;
}

/** O instante em milissegundos, ou `null` quando o texto não é uma data legível. */
export function parseInstant(at: string | undefined | null): number | null {
  if (!at) return null;
  const ms = Date.parse(at);
  return Number.isNaN(ms) ? null : ms;
}

/** "14:03:05" no fuso local (ou em `timeZone`, para testes estáveis). */
export function formatClock(instant: number, timeZone?: string): string {
  return formatter(clockFormats, timeZone, {
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
    hourCycle: 'h23'
  }).format(instant);
}

/** Data e hora completas, para o `title` do horário. */
export function formatInstant(instant: number, timeZone?: string): string {
  return formatter(instantFormats, timeZone, { dateStyle: 'short', timeStyle: 'medium', hourCycle: 'h23' }).format(
    instant
  );
}

/** "2,4 s", "1 min 12 s", "1 h 5 min". Arredonda antes de escolher a unidade, para nunca mostrar "60,0 s". */
export function formatDuration(ms: number): string {
  const tenths = Math.round(ms / 100);
  if (tenths < 600) return `${(tenths / 10).toFixed(1).replace('.', ',')} s`;
  const totalSeconds = Math.round(ms / 1000);
  const hours = Math.floor(totalSeconds / 3600);
  const minutes = Math.floor((totalSeconds % 3600) / 60);
  const seconds = totalSeconds % 60;
  if (hours > 0) return minutes > 0 ? `${hours} h ${minutes} min` : `${hours} h`;
  return seconds > 0 ? `${minutes} min ${seconds} s` : `${minutes} min`;
}
