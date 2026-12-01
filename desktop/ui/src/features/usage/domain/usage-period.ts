export type PeriodId = '7d' | '30d' | '90d' | 'all';

export interface PeriodOption {
  value: PeriodId;
  label: string;
  /** `null` é "tudo": sem limite de data. */
  days: number | null;
}

export const PERIODS: readonly PeriodOption[] = [
  { value: '7d', label: 'Últimos 7 dias', days: 7 },
  { value: '30d', label: 'Últimos 30 dias', days: 30 },
  { value: '90d', label: 'Últimos 90 dias', days: 90 },
  { value: 'all', label: 'Tudo', days: null }
];

export const DEFAULT_PERIOD: PeriodId = '30d';

/** Os dois extremos que o motor aceita, em ISO 8601. Vazio é "tudo": o motor lê o que existir em disco. */
export interface UsageRange {
  from?: string;
  to?: string;
}

const DAY_MS = 24 * 60 * 60 * 1000;

export function periodRange(period: PeriodId, now: Date): UsageRange {
  const { days } = PERIODS.find((option) => option.value === period) ?? PERIODS[PERIODS.length - 1]!;
  if (days === null) return {};
  return { from: new Date(now.getTime() - days * DAY_MS).toISOString(), to: now.toISOString() };
}

/** Para a frase que descreve o que a tela mostra, depois de "Uso de modelos". */
export function periodPhrase(period: PeriodId): string {
  switch (period) {
    case '7d':
      return 'nos últimos 7 dias';
    case '30d':
      return 'nos últimos 30 dias';
    case '90d':
      return 'nos últimos 90 dias';
    default:
      return 'em todo o histórico';
  }
}
