import { readUiLocale } from '@/shared/i18n';

const formatters = (locale: string) => ({
  time: new Intl.DateTimeFormat(locale, { hour: '2-digit', minute: '2-digit' }),
  date: new Intl.DateTimeFormat(locale, { day: '2-digit', month: '2-digit', year: 'numeric' })
});

const startOfDay = (ms: number) => {
  const d = new Date(ms);
  d.setHours(0, 0, 0, 0);
  return d.getTime();
};

const recentWord = (locale: string, which: 'today' | 'yesterday') => {
  if (locale.startsWith('en')) return which === 'today' ? 'Today' : 'Yesterday';
  return which === 'today' ? 'Hoje' : 'Ontem';
};

/** `now` existe para o teste fixar o relógio. */
export function formatRecentDate(ms: number, now: number = Date.now(), locale: string = readUiLocale()): string {
  const days = Math.round((startOfDay(now) - startOfDay(ms)) / 86_400_000);
  if (days === 0) return recentWord(locale, 'today');
  if (days === 1) return recentWord(locale, 'yesterday');
  return formatters(locale).date.format(ms);
}

export function formatRecentDateTime(ms: number, now: number = Date.now(), locale: string = readUiLocale()): string {
  return `${formatRecentDate(ms, now, locale)} · ${formatters(locale).time.format(ms)}`;
}

/** Um valor que não é data aparece como veio, em vez de "Invalid Date". */
export function formatEngineDate(iso: string, now: number = Date.now(), locale: string = readUiLocale()): string {
  const ms = Date.parse(iso);
  if (Number.isNaN(ms)) return iso;
  const connector = locale.startsWith('en') ? ' at ' : ' às ';
  return `${formatRecentDate(ms, now, locale).toLowerCase()}${connector}${formatters(locale).time.format(ms)}`;
}
