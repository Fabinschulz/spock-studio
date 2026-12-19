import type { SearchSummary } from '@/shared/schema';
import { LineChart } from '@mui/x-charts/LineChart';

import {
  CHART_COLOR,
  daySeries,
  durationSummary,
  measuredDays,
  volumeSummary
} from '../../domain/search/search-charts';
import { axisCount, dayAxis, markFor } from '../../domain/search/search-chart-axes';
import { formatMs } from '../../domain/search/search-executions';
import { Figure } from './search-chart-figure';
import { localeText } from './search-chart-options';
import styles from './search.module.scss';

/** Buscas e buscas sem resultado por dia, e o tempo de execução por dia. A tabela "Por dia" vem logo abaixo. */
export function DailyCharts({ days }: { days: SearchSummary['days'] }) {
  const series = daySeries(days);
  if (series.days.length === 0) return null;
  if (series.days.length === 1) {
    return (
      <p className={styles.note}>
        As buscas guardadas são de um dia só: os gráficos por dia aparecem a partir de dois dias.
      </p>
    );
  }
  const few = series.days.length <= 31;
  const timed = measuredDays(series) >= 2;

  return (
    <div className={styles.charts}>
      <div className={styles.block}>
        <h4 className={styles.subTitle}>Buscas por dia</h4>
        <Figure summary={volumeSummary(series)}>
          <LineChart
            height={240}
            localeText={localeText}
            xAxis={[dayAxis(series.days)]}
            yAxis={[{ min: 0, tickMinStep: 1, width: 40, valueFormatter: axisCount }]}
            series={[
              {
                id: 'executions',
                label: 'Buscas',
                data: series.executions,
                color: CHART_COLOR.lexical,
                curve: 'linear',
                showMark: markFor(series.executions, few)
              },
              {
                id: 'noResult',
                label: 'Sem resultado',
                data: series.noResult,
                color: CHART_COLOR.symbol,
                curve: 'linear',
                showMark: markFor(series.noResult, few)
              }
            ]}
            grid={{ horizontal: true }}
          />
        </Figure>
      </div>
      <div className={styles.block}>
        <h4 className={styles.subTitle}>Tempo de execução por dia</h4>
        {timed ? (
          <Figure summary={durationSummary(series)}>
            <LineChart
              height={240}
              localeText={localeText}
              xAxis={[dayAxis(series.days)]}
              yAxis={[
                { min: 0, width: 80, valueFormatter: (value: number | null) => (value === null ? '' : formatMs(value)) }
              ]}
              series={[
                {
                  id: 'median',
                  label: 'Mediana',
                  data: series.median,
                  color: CHART_COLOR.lexical,
                  curve: 'linear',
                  showMark: markFor(series.median, few),
                  valueFormatter: (value) => (value === null ? 'Sem amostra' : formatMs(value))
                },
                {
                  id: 'p95',
                  label: 'Percentil 95',
                  data: series.p95,
                  color: CHART_COLOR.symbol,
                  curve: 'linear',
                  showMark: markFor(series.p95, few),
                  valueFormatter: (value) => (value === null ? 'Sem amostra' : formatMs(value))
                }
              ]}
              grid={{ horizontal: true }}
            />
          </Figure>
        ) : (
          <p className={styles.note}>
            Menos de dois dias têm busca que consultou um índice: não há linha de tempo para desenhar.
          </p>
        )}
      </div>
    </div>
  );
}
