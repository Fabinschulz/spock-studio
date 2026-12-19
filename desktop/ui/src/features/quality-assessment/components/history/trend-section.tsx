import { PageSection } from '@/shared/components';
import type { TrendPoint } from '@/shared/schema';
import { formatEngineDate, plural, themeColor } from '@/shared/utils';
import { Disclosure } from '@mariliz/ui-kit';
import { LineChart } from '@mui/x-charts/LineChart';

import { rateLabel, verdictLabel } from '../../domain/labels';
import styles from './history.module.scss';
import commonStyles from '../common/common.module.scss';

interface TrendSectionProps {
  trend: readonly TrendPoint[];
  /** A partir de quantas execuções o gráfico aparece. Abaixo disso só a tabela. */
  minimum: number;
  formula: string;
}

const localeText = { a11yNoValue: 'sem valor', noData: 'Sem dados para exibir' };
const axisPercent = (value: number | null): string => (value === null ? '' : `${value}%`);

/**
 * A tendência da taxa de aprovação, com uma execução terminada por avaliação (a última). Com poucas execuções uma linha
 * parece dizer mais do que os dados dizem: abaixo do mínimo a tela mostra só a tabela, com o motivo escrito.
 */
export function TrendSection({ trend, minimum, formula }: TrendSectionProps) {
  const enough = trend.length >= minimum;
  return (
    <PageSection title="Tendência">
      {trend.length === 0 ? (
        <p className={commonStyles.muted}>
          Nenhuma execução terminada neste projeto ainda: não há tendência para mostrar.
        </p>
      ) : (
        <>
          {enough ? (
            <TrendChart trend={trend} />
          ) : (
            <p className={commonStyles.muted}>
              {`O gráfico aparece a partir de ${plural(minimum, 'execução terminada', 'execuções terminadas')}; há ${trend.length}. Com menos que isso uma linha sugeriria uma tendência que os dados ainda não sustentam. A tabela mostra os números.`}
            </p>
          )}
          <TrendTable trend={trend} />
        </>
      )}
      {formula ? <p className={commonStyles.muted}>{formula}</p> : null}
    </PageSection>
  );
}

function TrendChart({ trend }: { trend: readonly TrendPoint[] }) {
  const first = trend[0]!;
  const last = trend[trend.length - 1]!;
  const summary = `Taxa de aprovação em ${trend.length} execuções terminadas, de ${formatEngineDate(first.finishedAt)} a ${formatEngineDate(last.finishedAt)}: de ${rateLabel(first.rate)} para ${rateLabel(last.rate)}.`;
  return (
    <figure className={styles.chart} aria-label={summary}>
      <LineChart
        height={220}
        localeText={localeText}
        xAxis={[
          {
            data: trend.map((_, index) => index),
            scaleType: 'point',
            valueFormatter: (index: number) => formatEngineDate(trend[index]!.finishedAt)
          }
        ]}
        yAxis={[{ min: 0, max: 100, width: 48, valueFormatter: axisPercent }]}
        series={[
          {
            id: 'rate',
            label: 'Taxa de aprovação',
            data: trend.map((point) => (point.rate === null ? null : Math.round(point.rate * 100))),
            color: themeColor('--tone-info-fg', '#8cc8f0'),
            curve: 'linear',
            showMark: true,
            valueFormatter: axisPercent
          }
        ]}
        grid={{ horizontal: true }}
      />
    </figure>
  );
}

function TrendTable({ trend }: { trend: readonly TrendPoint[] }) {
  return (
    <Disclosure summary="Ver em tabela">
      <div className={commonStyles.tableWrap}>
        <table className={commonStyles.table}>
          <caption className="visually-hidden">
            Última execução terminada de cada avaliação, da mais antiga à mais nova.
          </caption>
          <thead>
            <tr>
              <th scope="col">Terminou em</th>
              <th scope="col">Passaram</th>
              <th scope="col">Falharam</th>
              <th scope="col">Sem conclusão</th>
              <th scope="col">Bloqueados</th>
              <th scope="col">Não rodaram</th>
              <th scope="col">Taxa</th>
              <th scope="col">Veredito</th>
            </tr>
          </thead>
          <tbody>
            {trend.map((point) => (
              <tr key={`${point.assessmentId}-${point.finishedAt}`}>
                <td>{formatEngineDate(point.finishedAt)}</td>
                <td>{point.totals.passed}</td>
                <td>{point.totals.failed}</td>
                <td>{point.totals.inconclusive}</td>
                <td>{point.totals.blocked}</td>
                <td>{point.totals.notRun}</td>
                <td>{rateLabel(point.rate)}</td>
                <td>{verdictLabel(point.verdict)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Disclosure>
  );
}
