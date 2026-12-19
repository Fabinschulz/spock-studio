import { CHART_COLOR } from './search-charts';
import { formatUnit } from './search-evals';
import { formatDay, type ChannelKey } from './search-executions';

/** No eixo a nota aparece com as casas que o passo da escala pede; na dica e na tabela, com as 6 do índice. */
export const axisScore = (value: number | null): string =>
  value === null ? '' : value.toLocaleString('pt-BR', { maximumFractionDigits: 4 });

export const axisCount = (value: number | null): string => (value === null ? '' : value.toLocaleString('pt-BR'));

/** Uma medida de 0 a 1 em texto, ou "Sem medida" quando a medição não a trouxe. */
export const unitOrEmpty = (value: number | null): string => (value === null ? 'Sem medida' : formatUnit(value));

/** O dia curto do eixo: dia e mês, sem o ano. */
export const shortDay = (day: string): string => formatDay(day).slice(0, 5);

/** O eixo de dias: curto nas marcas, completo na dica e no anúncio do teclado. */
export const dayAxis = (days: readonly string[]) => ({
  data: [...days],
  scaleType: 'point' as const,
  valueFormatter: (day: string, context: { location: string }) =>
    context.location === 'tick' ? shortDay(day) : formatDay(day)
});

/** Marca em todo ponto quando são poucos; quando são muitos, só no ponto isolado entre dias sem valor, que sem ela sumiria. */
export const markFor =
  (data: readonly (number | null)[], few: boolean) =>
  ({ index }: { index: number }): boolean =>
    few || ((data[index - 1] ?? null) === null && (data[index + 1] ?? null) === null);

export const CHANNEL_COLOR: Record<ChannelKey, string> = {
  lexical: CHART_COLOR.lexical,
  symbol: CHART_COLOR.symbol,
  both: CHART_COLOR.neutral,
  map: CHART_COLOR.map,
  unknown: CHART_COLOR.neutral
};
