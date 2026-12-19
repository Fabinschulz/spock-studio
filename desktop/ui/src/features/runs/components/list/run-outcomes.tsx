import type { Resource } from '@/shared/hooks';
import { PageSection, ResourceView } from '@/shared/components';
import type { RunOutcomeSeries } from '@/shared/schema';
import { plural, themeColor } from '@/shared/utils';
import { Disclosure } from '@mariliz/ui-kit';
import { BarChart, barClasses } from '@mui/x-charts/BarChart';

import {
  axisStep,
  MIN_OUTCOME_RUNS,
  OUTCOME_LABEL,
  readOutcomes,
  type OutcomeBar,
  type OutcomeReading,
  type OutcomeUnit
} from '../../domain/run-outcomes';
import styles from './run-outcomes.module.scss';

const localeText = { a11yNoValue: 'sem valor', noData: 'Sem dados para exibir' };
const axisCount = (value: number | null): string => (value === null ? '' : value.toLocaleString('pt-BR'));
// Um fio da cor da superfície separa os segmentos empilhados, para a divisa não depender só da troca de cor.
const SEGMENT_GAP = { [`& .${barClasses.element}`]: { stroke: 'var(--color-surface)', strokeWidth: 2 } };

const UNIT_NAME: Record<OutcomeUnit, { by: string; one: string; two: string }> = {
  day: { by: 'dia', one: 'um dia só', two: 'dois dias' },
  week: { by: 'semana', one: 'uma semana só', two: 'duas semanas' }
};

/**
 * Como as execuções terminaram, por dia ou semana, contado pelo motor sobre todo o recorte da tela (projeto, tipo e período
 * dos filtros), e não só sobre o que a lista já carregou. O gráfico só aparece com {@link MIN_OUTCOME_RUNS} execuções
 * terminadas e dois dias (ou semanas) com resultado; abaixo disso a tela diz quantas faltam e mostra o que há em tabela.
 */
export function RunOutcomes({
  resource,
  byState,
  ignoredFilters
}: {
  /** Nulo com um estado escolhido: a leitura nem é pedida. */
  resource: Resource<RunOutcomeSeries | null>;
  /** Com um estado escolhido nos filtros todas as execuções lidas têm o mesmo resultado: não há o que comparar. */
  byState: boolean;
  /** Filtros que só a lista usa (efeito e busca): o gráfico não os aplica, e a tela diz isso. */
  ignoredFilters: boolean;
}) {
  return (
    <PageSection title="Evolução do resultado">
      {byState ? (
        <p className={styles.muted}>
          Com um estado escolhido nos filtros todas as execuções têm o mesmo resultado: tire o filtro de estado para ver
          a evolução.
        </p>
      ) : (
        <>
          <ResourceView
            resource={resource}
            loading="Lendo o resultado das execuções…"
            fallbackError="Não foi possível ler o resultado das execuções."
          >
            {(data) => (data === null ? null : <Body reading={readOutcomes(data)} ignoredFilters={ignoredFilters} />)}
          </ResourceView>
          <p className={styles.muted}>
            Todo workflow concluído aparece como "Concluída com ressalvas", por desenho do motor, qualquer que seja o
            resultado da avaliação por modelo. O veredito dela fica em "Veredito por execução", mais abaixo.
          </p>
        </>
      )}
    </PageSection>
  );
}

function Body({ reading, ignoredFilters }: { reading: OutcomeReading; ignoredFilters: boolean }) {
  const filters = ignoredFilters ? (
    <p className={styles.muted}>
      Os filtros de efeito e de busca valem só para o histórico abaixo; este gráfico não os usa.
    </p>
  ) : null;

  if (reading.kind === 'none') {
    return (
      <>
        <p className={styles.muted}>
          Nenhuma execução terminada neste recorte: ainda não há resultado para acompanhar ao longo do tempo.
        </p>
        {filters}
      </>
    );
  }
  if (reading.kind === 'few') {
    return (
      <>
        <p className={styles.muted}>
          {`O gráfico aparece a partir de ${plural(MIN_OUTCOME_RUNS, 'execução terminada', 'execuções terminadas')}; há ${reading.closed}, faltam ${reading.missing}. Com menos que isso as barras sugeririam uma tendência que os dados ainda não sustentam. A tabela mostra o que há.`}
        </p>
        <OutsideNote outside={reading.outside} />
        <OutcomeTable bars={reading.bars} unit={reading.unit} />
        {filters}
      </>
    );
  }
  if (reading.kind === 'single') {
    const unit = UNIT_NAME[reading.unit];
    return (
      <>
        <p className={styles.muted}>
          {`As ${plural(reading.closed, 'execução terminada', 'execuções terminadas')} deste recorte são de ${unit.one}: a evolução aparece a partir de ${unit.two} com resultado. Amplie o período para ver.`}
        </p>
        <OutcomeTable bars={reading.bars} unit={reading.unit} />
        {filters}
      </>
    );
  }

  const unit = UNIT_NAME[reading.unit];
  const { counts } = reading;
  const summary = `Resultado de ${plural(reading.closed, 'execução terminada', 'execuções terminadas')} por ${unit.by}, de ${reading.from} a ${reading.to}: ${plural(counts.completed, 'concluída', 'concluídas')}, ${counts.limited} com ressalvas e ${counts.failed} com falha.`;
  const byStart = new Map(reading.bars.map((bar) => [bar.start, bar]));
  const step = axisStep(reading.bars.length);
  const series = [
    { id: 'completed', label: 'Concluídas', key: 'completed', token: '--tone-success-fg', fallback: '#5fd08a' },
    { id: 'limited', label: 'Com ressalvas', key: 'limited', token: '--tone-warning-fg', fallback: '#e9b44c' },
    { id: 'failed', label: 'Com falha', key: 'failed', token: '--tone-danger-fg', fallback: '#f2766e' }
  ] as const;
  return (
    <>
      <figure className={styles.chart} aria-label={summary}>
        <BarChart
          height={220}
          localeText={localeText}
          xAxis={[
            {
              data: reading.bars.map((bar) => bar.start),
              scaleType: 'band',
              categoryGapRatio: 0.3,
              // No eixo cabe só dia e mês; o período inteiro fica na dica.
              tickLabelInterval: (_value: string, index: number) => index % step === 0,
              valueFormatter: (start: string, context: { location: string }) =>
                context.location === 'tick' ? (byStart.get(start)?.short ?? start) : (byStart.get(start)?.full ?? start)
            }
          ]}
          yAxis={[{ min: 0, tickMinStep: 1, width: 40, valueFormatter: axisCount }]}
          series={series.map((item) => ({
            id: item.id,
            label: item.label,
            data: reading.bars.map((bar) => bar[item.key]),
            stack: 'outcome',
            color: themeColor(item.token, item.fallback),
            valueFormatter: (value: number | null) => axisCount(value)
          }))}
          grid={{ horizontal: true }}
          sx={SEGMENT_GAP}
        />
      </figure>
      <p className={styles.muted}>
        {`${summary} Cada barra é um ${unit.by}, no fuso deste computador; ${reading.unit === 'week' ? 'a semana começa na segunda-feira; ' : ''}sem execução terminada no ${unit.by}, sem barra. A contagem vale para todas as execuções do recorte, não só as já carregadas no histórico.`}
      </p>
      <OutsideNote outside={reading.outside} />
      <OutcomeTable bars={reading.bars} unit={reading.unit} />
      {filters}
    </>
  );
}

function OutsideNote({ outside }: { outside: number }) {
  if (outside === 0) return null;
  return (
    <p className={styles.muted}>
      {`${plural(outside, 'execução terminada', 'execuções terminadas')} de semanas mais antigas contam no recorte, mas ficaram fora das barras.`}
    </p>
  );
}

function OutcomeTable({ bars, unit }: { bars: readonly OutcomeBar[]; unit: OutcomeUnit }) {
  const withResults = bars.filter((bar) => bar.completed + bar.limited + bar.failed > 0);
  return (
    <Disclosure summary="Ver em tabela">
      <div className={styles.tableWrap}>
        <table className={styles.table}>
          <caption className="visually-hidden">
            {`Quantas execuções terminaram de cada jeito, por ${UNIT_NAME[unit].by}. Os períodos sem execução terminada não aparecem.`}
          </caption>
          <thead>
            <tr>
              <th scope="col">{unit === 'week' ? 'Semana' : 'Dia'}</th>
              <th scope="col">{OUTCOME_LABEL.completed}</th>
              <th scope="col">{OUTCOME_LABEL.limited}</th>
              <th scope="col">{OUTCOME_LABEL.failed}</th>
            </tr>
          </thead>
          <tbody>
            {withResults.map((bar) => (
              <tr key={bar.start}>
                <th scope="row">{bar.full}</th>
                <td>{bar.completed}</td>
                <td>{bar.limited}</td>
                <td>{bar.failed}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Disclosure>
  );
}
