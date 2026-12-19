import { ScrollRegion } from '@/shared/components';
import { Disclosure } from '@mariliz/ui-kit';
import { lineClasses, LineChart } from '@mui/x-charts/LineChart';

import { formatEngineDate, plural } from '@/shared/utils';

import {
  EVAL_COLOR,
  evalSeriesSummary,
  evalTickLabel,
  oneQuestionWeight,
  type EvalSeries
} from '../../domain/search/search-charts';
import { unitOrEmpty } from '../../domain/search/search-chart-axes';
import { formatUnit } from '../../domain/search/search-evals';
import { Figure } from './search-chart-figure';
import { LABELED_AXIS, localeText, TALL_TABLE } from './search-chart-options';
import styles from './search.module.scss';

// Cada linha tem a cor e o traço próprios: quem não distingue as cores ainda separa as linhas, além da legenda.
const EVAL_LINE_STYLE = {
  [`& .${lineClasses.line}[data-series-id="hitRate"]`]: { strokeDasharray: '8 4' },
  [`& .${lineClasses.line}[data-series-id="mrr"]`]: { strokeDasharray: '2 4' }
};

/**
 * A qualidade da busca nas medições do mesmo gabarito, uma depois da outra. As três médias vão de 0 a 1 e dividem o eixo
 * porque têm a mesma escala; a tabela traz os mesmos números e o que o registro sabe do índice de cada medição.
 */
export function EvalEvolutionChart({ series }: { series: EvalSeries }) {
  const { points, k } = series;
  const weight = oneQuestionWeight(series);
  if (points.length < 2) {
    return (
      <p className={styles.note}>
        Só há {points.length === 1 ? 'uma medição' : 'medições'} deste gabarito com este limite e este filtro de stack:
        a evolução aparece a partir de duas.
      </p>
    );
  }
  const ids = points.map((point) => point.id);
  const when = new Map(points.map((point) => [point.id, point.measuredAt]));

  return (
    <>
      <Figure summary={evalSeriesSummary(series)}>
        <LineChart
          height={260}
          localeText={localeText}
          xAxis={[
            {
              data: ids,
              scaleType: 'point',
              height: LABELED_AXIS,
              label: 'Medição',
              valueFormatter: (id: string, context: { location: string }) => {
                const iso = when.get(id) ?? id;
                return context.location === 'tick' ? evalTickLabel(iso) : formatEngineDate(iso);
              }
            }
          ]}
          yAxis={[{ min: 0, max: 1, width: 56, valueFormatter: (value: number | null) => unitOrEmpty(value) }]}
          series={[
            {
              id: 'recall',
              label: `Recall@${k}`,
              data: points.map((point) => point.recall),
              color: EVAL_COLOR.recall,
              curve: 'linear',
              showMark: true,
              valueFormatter: unitOrEmpty
            },
            {
              id: 'hitRate',
              label: `Hit Rate@${k}`,
              data: points.map((point) => point.hitRate),
              color: EVAL_COLOR.hitRate,
              curve: 'linear',
              showMark: true,
              valueFormatter: unitOrEmpty
            },
            {
              id: 'mrr',
              label: 'MRR',
              data: points.map((point) => point.mrr),
              color: EVAL_COLOR.mrr,
              curve: 'linear',
              showMark: true,
              valueFormatter: unitOrEmpty
            }
          ]}
          grid={{ horizontal: true }}
          sx={EVAL_LINE_STYLE}
        />
      </Figure>
      <p className={styles.note}>
        Cada ponto é a média das {series.questions} perguntas do gabarito em uma medição, de 0 a 1. Uma pergunta muda
        cada média em {formatUnit(weight)}: variação menor que isso não é sinal de que a busca mudou.
        {series.excluded > 0
          ? ` ${plural(series.excluded, 'medição do mesmo gabarito ficou fora', 'medições do mesmo gabarito ficaram fora')} do gráfico por ${series.excluded === 1 ? 'ter' : 'terem'} outro limite de trechos ou outro filtro de stack.`
          : ''}
      </p>
      <Disclosure summary={`Medições do gráfico em tabela (${points.length})`}>
        <ScrollRegion className={TALL_TABLE} label="Medições do gráfico de evolução">
          <table className={styles.table}>
            <caption>
              Da mais antiga para a mais recente. A geração do índice diz quando o índice mudou entre duas medições; o
              registro não guarda a versão do código da busca, então a mudança de um número não tem causa atribuída.
            </caption>
            <thead>
              <tr>
                <th scope="col">Quando</th>
                <th scope="col">Índice</th>
                <th scope="col" className={styles.numeric}>
                  Recall@{k}
                </th>
                <th scope="col" className={styles.numeric}>
                  Hit Rate@{k}
                </th>
                <th scope="col" className={styles.numeric}>
                  MRR
                </th>
              </tr>
            </thead>
            <tbody>
              {points.map((point) => (
                <tr key={point.id}>
                  <th scope="row" className={styles.nowrap}>
                    {formatEngineDate(point.measuredAt)}
                  </th>
                  <td className={styles.mono}>{point.indexGeneration ?? 'Sem geração'}</td>
                  <td className={styles.numeric}>{unitOrEmpty(point.recall)}</td>
                  <td className={styles.numeric}>{unitOrEmpty(point.hitRate)}</td>
                  <td className={styles.numeric}>{formatUnit(point.mrr)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </ScrollRegion>
      </Disclosure>
    </>
  );
}
