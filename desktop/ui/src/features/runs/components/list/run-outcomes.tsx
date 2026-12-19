import { PageSection } from '@/shared/components';
import { formatEngineDate, plural, runKindLabel, themeColor } from '@/shared/utils';
import { Disclosure } from '@mariliz/ui-kit';
import { LineChart } from '@mui/x-charts/LineChart';

import {
  MIN_OUTCOME_RUNS,
  OUTCOME_LABEL,
  OUTCOME_LEVEL,
  readOutcomes,
  type OutcomePoint,
  type OutcomeReading
} from '../../domain/run-outcomes';
import type { RunItem } from '@/shared/schema';
import styles from './run-outcomes.module.scss';

const localeText = { a11yNoValue: 'sem valor', noData: 'Sem dados para exibir' };
const LEVEL_LABEL = [OUTCOME_LABEL.failed, 'Com ressalvas', 'Concluída'];
const axisLevel = (value: number | null): string => (value === null ? '' : (LEVEL_LABEL[value] ?? ''));
const shortDate = (iso: string): string =>
  new Date(iso).toLocaleString('pt-BR', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' });

/**
 * Como cada execução terminou, da mais antiga à mais nova, entre as já carregadas. O gráfico só aparece com {@link MIN_OUTCOME_RUNS} execuções
 * terminadas; abaixo disso a tela diz quantas faltam e mostra o que há em tabela. `As execuções vêm do que a tela já carregou, não de uma leitura própria.
 */
export function RunOutcomes({
  runs,
  byState,
  hasMore
}: {
  runs: readonly RunItem[];
  /** Com um estado escolhido nos filtros todas as execuções lidas têm o mesmo resultado: não há o que comparar. */
  byState: boolean;
  /** Há páginas mais antigas ainda não carregadas. */
  hasMore: boolean;
}) {
  return (
    <PageSection title="Evolução do resultado">
      {byState ? (
        <p className={styles.muted}>
          Com um estado escolhido nos filtros todas as execuções lidas têm o mesmo resultado: tire o filtro de estado
          para ver a evolução.
        </p>
      ) : (
        <>
          <Body reading={readOutcomes(runs)} />
          {hasMore ? (
            <p className={styles.muted}>
              Considera só as execuções já carregadas; carregue mais no histórico para incluir as mais antigas.
            </p>
          ) : null}
        </>
      )}
    </PageSection>
  );
}

function Body({ reading }: { reading: OutcomeReading }) {
  if (reading.kind === 'none') {
    return (
      <p className={styles.muted}>
        Nenhuma execução terminada nas já carregadas: ainda não há resultado para acompanhar ao longo do tempo.
      </p>
    );
  }
  if (reading.kind === 'few') {
    return (
      <>
        <p className={styles.muted}>
          {`O gráfico aparece a partir de ${plural(MIN_OUTCOME_RUNS, 'execução terminada', 'execuções terminadas')}; há ${reading.closed}, faltam ${reading.missing}. Com menos que isso uma linha sugeriria uma tendência que os dados ainda não sustentam. A tabela mostra o que há.`}
        </p>
        <OutcomeTable points={reading.points} />
      </>
    );
  }
  const first = reading.points[0]!;
  const last = reading.points[reading.points.length - 1]!;
  const summary = `Resultado de ${reading.closed} execuções terminadas, de ${formatEngineDate(first.startedAt)} a ${formatEngineDate(last.startedAt)}: ${reading.counts.completed} concluídas, ${reading.counts.limited} com ressalvas e ${reading.counts.failed} com falha.`;
  return (
    <>
      <figure className={styles.chart} aria-label={summary}>
        <LineChart
          height={200}
          margin={{ right: 40 }}
          localeText={localeText}
          xAxis={[
            {
              data: reading.points.map((_, index) => index),
              scaleType: 'point',
              // No eixo cabe só dia e hora ("hoje às 00:17" corta e repete); a data completa fica na dica.
              valueFormatter: (index: number, context: { location: string }) =>
                context.location === 'tick'
                  ? shortDate(reading.points[index]!.startedAt)
                  : formatEngineDate(reading.points[index]!.startedAt)
            }
          ]}
          yAxis={[{ min: 0, max: 2, width: 132, tickInterval: [0, 1, 2], valueFormatter: axisLevel }]}
          series={[
            {
              id: 'outcome',
              label: 'Resultado da execução',
              data: reading.points.map((point) => OUTCOME_LEVEL[point.outcome]),
              color: themeColor('--tone-info-fg', '#8cc8f0'),
              curve: 'linear',
              showMark: true,
              valueFormatter: (level: number | null) => axisLevel(level)
            }
          ]}
          grid={{ horizontal: true }}
        />
      </figure>
      <p className={styles.muted}>
        {`${summary} ${reading.cut > 0 ? `As ${reading.cut} mais antigas ficaram de fora do gráfico. ` : ''}Cada ponto é uma execução, na ordem em que começou.`}
      </p>
      <OutcomeTable points={reading.points} />
    </>
  );
}

function OutcomeTable({ points }: { points: readonly OutcomePoint[] }) {
  return (
    <Disclosure summary="Ver em tabela">
      <div className={styles.tableWrap}>
        <table className={styles.table}>
          <caption className="visually-hidden">
            Resultado de cada execução terminada, da mais antiga à mais nova.
          </caption>
          <thead>
            <tr>
              <th scope="col">Começou em</th>
              <th scope="col">Tipo</th>
              <th scope="col">Resultado</th>
            </tr>
          </thead>
          <tbody>
            {points.map((point) => (
              <tr key={point.runId}>
                <td>{formatEngineDate(point.startedAt)}</td>
                <td>{runKindLabel(point.kind)}</td>
                <td>{OUTCOME_LABEL[point.outcome]}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Disclosure>
  );
}
