import { ScrollRegion } from '@/shared/components';
import type { SearchTrace } from '@/shared/schema';
import { Disclosure } from '@mariliz/ui-kit';
import { ChartsReferenceLine } from '@mui/x-charts/ChartsReferenceLine';
import { LineChart } from '@mui/x-charts/LineChart';

import { CHART_COLOR, curveSummary, scoreCurve } from '../../domain/search/search-charts';
import { axisScore } from '../../domain/search/search-chart-axes';
import { formatScore } from '../../domain/search/search-executions';
import { Figure } from './search-chart-figure';
import { LABELED_AXIS, localeText, TALL_TABLE } from './search-chart-options';
import styles from './search.module.scss';

/** A nota de cada candidato na ordem final, com o ponto em que o limite fechou. */
export function ScoreCurveChart({ trace }: { trace: SearchTrace }) {
  const curve = scoreCurve(trace);
  const { scores, examined } = curve;
  if (scores.length < 2) {
    return (
      <p className={styles.note}>
        {scores.length === 0
          ? 'Nenhum candidato chegou à seleção.'
          : `Um candidato só chegou à seleção, com nota ${formatScore(scores[0] ?? 0)}: não há curva para desenhar.`}
      </p>
    );
  }
  const positions = scores.map((_, index) => index + 1);
  const cut = examined !== null && examined < scores.length ? examined : null;

  return (
    <>
      <Figure summary={curveSummary(curve)}>
        <LineChart
          height={240}
          localeText={localeText}
          hideLegend
          xAxis={[
            {
              data: positions,
              scaleType: 'linear',
              min: 1,
              max: scores.length,
              tickMinStep: 1,
              label: 'Posição entre os candidatos',
              height: LABELED_AXIS,
              valueFormatter: (value: number) => (Number.isInteger(value) ? `${value}ª` : '')
            }
          ]}
          yAxis={[{ min: 0, width: 56, valueFormatter: axisScore }]}
          series={[
            {
              id: 'score',
              label: 'Nota final',
              data: scores,
              color: CHART_COLOR.neutral,
              curve: 'linear',
              showMark: scores.length <= 30,
              valueFormatter: (value) => (value === null ? '' : formatScore(value))
            }
          ]}
          grid={{ horizontal: true }}
        >
          {cut === null ? null : (
            <ChartsReferenceLine
              x={cut + 0.5}
              label="Limite"
              labelAlign="start"
              lineStyle={{ strokeDasharray: '4 3' }}
            />
          )}
        </LineChart>
      </Figure>
      <p className={styles.note}>
        {examined === null
          ? 'O rastro desta busca não deixa dizer em que posição o limite fechou.'
          : cut === null
            ? 'Nenhum candidato ficou depois do limite: todos foram examinados.'
            : `O limite fechou na ${examined}ª posição: ${curve.returned} devolvidos e ${curve.perFile} fora pelo teto por arquivo. Da ${examined + 1}ª em diante, ficaram fora do limite.`}{' '}
        A nota só ordena os candidatos desta busca: não é percentual e não se compara com a de outra busca.
      </p>
      <Disclosure summary={`Notas dos ${scores.length} candidatos em tabela`}>
        <ScrollRegion className={TALL_TABLE} label="Notas dos candidatos">
          <table className={styles.table}>
            <caption>Na ordem final da seleção, da maior nota para a menor.</caption>
            <thead>
              <tr>
                <th scope="col" className={styles.numeric}>
                  Posição
                </th>
                <th scope="col" className={styles.numeric}>
                  Nota final
                </th>
                <th scope="col">Situação</th>
              </tr>
            </thead>
            <tbody>
              {scores.map((score, index) => (
                <tr key={index}>
                  <th scope="row" className={styles.numeric}>
                    {index + 1}
                  </th>
                  <td className={styles.numeric}>{formatScore(score)}</td>
                  <td className={styles.muted}>
                    {examined === null ? 'Não informada' : index < examined ? 'Examinado' : 'Fora do limite'}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </ScrollRegion>
      </Disclosure>
    </>
  );
}
