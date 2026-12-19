import { ScrollRegion } from '@/shared/components';
import type { SearchTraceResult } from '@/shared/schema';
import { BarChart } from '@mui/x-charts/BarChart';

import { CHART_COLOR, compositionSummary, scoreComposition, scorePartLabel } from '../../domain/search/search-charts';
import { axisScore } from '../../domain/search/search-chart-axes';
import { formatScore } from '../../domain/search/search-executions';
import { Figure } from './search-chart-figure';
import { LABELED_AXIS, localeText, SEGMENT_GAP } from './search-chart-options';
import styles from './search.module.scss';

/** Quanto cada parcela pesou na nota de cada resultado, em barras empilhadas, e a tabela com as mesmas parcelas. */
export function CompositionChart({ results }: { results: readonly SearchTraceResult[] }) {
  const composition = scoreComposition(results);
  const { rows, keys, skipped } = composition;
  const skippedNote =
    skipped.length > 0 ? (
      <p className={styles.note}>
        Fora do desenho: {skipped.map((position) => `${position}º`).join(', ')}. As parcelas que o rastro guarda para
        {skipped.length === 1 ? ' esse resultado' : ' esses resultados'} não somam a nota final.
      </p>
    ) : null;
  if (rows.length === 0 || keys.length === 0) return skippedNote;

  return (
    <>
      <Figure summary={compositionSummary(composition)}>
        <BarChart
          layout="horizontal"
          height={rows.length * 30 + 110}
          localeText={localeText}
          yAxis={[
            {
              scaleType: 'band',
              data: rows.map((row) => `${row.position}º · ${formatScore(row.score)}`),
              // Sem formatador no eixo, a navegação por teclado anuncia a parcela sem dizer de qual resultado ela é.
              valueFormatter: (label: string) => label,
              categoryGapRatio: 0.45,
              width: 104
            }
          ]}
          xAxis={[{ min: 0, valueFormatter: axisScore, label: 'Nota final (soma das parcelas)', height: LABELED_AXIS }]}
          series={keys.map((key) => ({
            id: key,
            label: scorePartLabel(key),
            data: rows.map((row) => row.parts[key] ?? 0),
            stack: 'score',
            color: CHART_COLOR[key],
            valueFormatter: (value) => formatScore(value ?? 0)
          }))}
          borderRadius={4}
          grid={{ vertical: true }}
          sx={SEGMENT_GAP}
        />
      </Figure>
      <ScrollRegion className={styles.tableScroll} label="Parcelas da nota por resultado">
        <table className={styles.table}>
          <caption>
            As parcelas somam a nota final. Em resultado com peso de teste ou de comentário, cada parcela já entra
            multiplicada pelo peso.
          </caption>
          <thead>
            <tr>
              <th scope="col" className={styles.numeric}>
                Posição
              </th>
              {keys.map((key) => (
                <th key={key} scope="col" className={styles.numeric}>
                  {scorePartLabel(key)}
                </th>
              ))}
              <th scope="col" className={styles.numeric}>
                Nota final
              </th>
            </tr>
          </thead>
          <tbody>
            {rows.map((row) => (
              <tr key={row.position}>
                <th scope="row" className={styles.numeric}>
                  {row.position}
                </th>
                {keys.map((key) => (
                  <td key={key} className={styles.numeric}>
                    {formatScore(row.parts[key] ?? 0)}
                  </td>
                ))}
                <td className={styles.numeric}>{formatScore(row.score)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </ScrollRegion>
      {skippedNote}
    </>
  );
}
