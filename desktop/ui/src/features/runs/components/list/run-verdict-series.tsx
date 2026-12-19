import { PageSection, SelectInput } from '@/shared/components';
import type { RunItem } from '@/shared/schema';
import { plural, runKindLabel, themeColor } from '@/shared/utils';
import { Disclosure } from '@mariliz/ui-kit';
import { BarChart } from '@mui/x-charts/BarChart';
import { useMemo, useState } from 'react';

import { MIN_OUTCOME_RUNS } from '../../domain/run-outcomes';
import { VERDICT_SOURCE_HELP } from '../../domain/run-verdict';
import {
  LEVELS,
  readVerdictSeries,
  SOURCE_KIND_NAME,
  SOURCE_NAME,
  VERDICT_SOURCES,
  type VerdictCounts,
  type VerdictPoint,
  type VerdictSource
} from '../../domain/run-verdict-series';
import styles from './run-outcomes.module.scss';

const SOURCE_OPTIONS = VERDICT_SOURCES.map((source) => ({ value: source, label: SOURCE_NAME[source] }));

const localeText = { a11yNoValue: 'sem valor', noData: 'Sem dado para exibir' };

const when = (iso: string): string =>
  new Date(iso).toLocaleString('pt-BR', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' });

/**
 * O veredito das execuções já carregadas, de UMA fonte por vez (revisão de código ou avaliação por modelo): as duas têm
 * réguas próprias e nunca se somam. A agregação por período do motor (`run.outcomes`) não traz veredito, então esta série
 * lê os itens da lista e a tela diz isso.
 */
export function RunVerdictSeries({ runs, hasMore }: { runs: readonly RunItem[]; hasMore: boolean }) {
  const [source, setSource] = useState<VerdictSource>('code_review');
  const reading = useMemo(() => readVerdictSeries(runs, source), [runs, source]);

  return (
    <PageSection title="Veredito por execução">
      <SelectInput
        label="Fonte do veredito"
        size="small"
        fullWidth={false}
        value={source}
        onChange={(event) => setSource(event.target.value as VerdictSource)}
        options={SOURCE_OPTIONS}
      />
      <p className={styles.muted}>
        {`Considera as ${plural(reading.read, 'execução já carregada', 'execuções já carregadas')} no histórico${
          hasMore ? ' (há mais antigas ainda não carregadas)' : ''
        }, não todo o período: o gráfico de resultado acima é contado pelo motor, mas o veredito ainda não. Cobre só ${SOURCE_KIND_NAME[source]}; trabalho feito por um agente pela IDE ou pelo MCP não aparece. ${VERDICT_SOURCE_HELP[source]}`}
      </p>
      <Body reading={reading} />
    </PageSection>
  );
}

function Body({ reading }: { reading: ReturnType<typeof readVerdictSeries> }) {
  const { source, counts } = reading;
  if (reading.kind === 'none') {
    return (
      <>
        <p className={styles.muted}>
          {`Nenhuma das execuções lidas tem veredito de ${SOURCE_NAME[source].toLocaleLowerCase('pt-BR')}: ainda não há o que acompanhar.`}
        </p>
        <Legend counts={counts} source={source} />
      </>
    );
  }
  if (reading.kind === 'few') {
    return (
      <>
        <p className={styles.muted}>
          {`O gráfico aparece a partir de ${plural(MIN_OUTCOME_RUNS, 'execução com veredito', 'execuções com veredito')} desta fonte; há ${counts.withVerdict}, faltam ${reading.missing}. Execuções sem veredito não contam para esse mínimo. A tabela mostra o que há.`}
        </p>
        <Legend counts={counts} source={source} />
        <PointsTable points={reading.points} />
      </>
    );
  }

  const summary = `Veredito de ${SOURCE_NAME[source].toLocaleLowerCase('pt-BR')} de ${plural(counts.withVerdict, 'execução', 'execuções')}, da mais antiga à mais nova.`;
  const levels = LEVELS[source];
  const byIndex = reading.points;
  return (
    <>
      <figure className={styles.chart} aria-label={summary}>
        <BarChart
          height={220}
          localeText={localeText}
          xAxis={[
            {
              data: byIndex.map((_, index) => index),
              scaleType: 'band',
              categoryGapRatio: 0.3,
              // Com dezenas de execuções só as pontas ganham marca; o resto fica na dica e na tabela.
              tickLabelInterval: (_value: number, index: number) => index === 0 || index === byIndex.length - 1,
              valueFormatter: (index: number, context: { location: string }) => {
                const point = byIndex[index];
                if (!point) return '';
                return context.location === 'tick'
                  ? when(point.startedAt)
                  : `${when(point.startedAt)} · ${runKindLabel(point.kind)}`;
              }
            }
          ]}
          yAxis={[
            {
              min: 0,
              max: levels.length,
              tickMinStep: 1,
              width: 150,
              valueFormatter: (value: number) => levels.find((item) => item.level === value)?.label ?? ''
            }
          ]}
          series={[
            {
              id: 'verdict',
              label: SOURCE_NAME[source],
              data: byIndex.map((point) => point.level),
              color: themeColor('--tone-info-fg', '#6aa9f2'),
              valueFormatter: (value: number | null) => levels.find((item) => item.level === value)?.label ?? ''
            }
          ]}
          grid={{ horizontal: true }}
        />
      </figure>
      <p className={styles.muted}>
        {`${summary} Da pior para a melhor: ${levels.map((item) => item.label).join(', ')}. A altura só ordena os níveis: a distância entre eles não mede nada, e esta série não faz média nem nota.`}
      </p>
      <Legend counts={counts} source={source} />
      <PointsTable points={reading.points} />
    </>
  );
}

function Legend({ counts, source }: { counts: VerdictCounts; source: VerdictSource }) {
  const other = source === 'code_review' ? 'avaliação por modelo' : 'revisão de código';
  const parts = [
    `${counts.withVerdict} com veredito`,
    `${counts.notRun} em que a fonte não rodou`,
    `${counts.none} sem veredito`,
    `${counts.notApplicable} em tipos de execução em que o veredito não se aplica`,
    `${counts.otherSource} com veredito só de ${other}`
  ];
  if (counts.noData > 0) parts.push(`${counts.noData} sem dado (o motor não informou)`);
  return <p className={styles.muted}>{`Execuções lidas: ${parts.join('; ')}.`}</p>;
}

function PointsTable({ points }: { points: readonly VerdictPoint[] }) {
  return (
    <Disclosure summary="Ver em tabela">
      <div className={styles.tableWrap}>
        <table className={styles.table}>
          <caption className="visually-hidden">
            Veredito de cada execução, na fonte escolhida, da mais antiga à mais nova. As que não têm veredito, não
            rodaram ou não se aplicam não aparecem na tabela; estão contadas acima.
          </caption>
          <thead>
            <tr>
              <th scope="col">Quando</th>
              <th scope="col">Tipo</th>
              <th scope="col">Veredito</th>
            </tr>
          </thead>
          <tbody>
            {points.map((point) => (
              <tr key={point.runId}>
                <th scope="row">{when(point.startedAt)}</th>
                <td>{runKindLabel(point.kind)}</td>
                <td>{point.label}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Disclosure>
  );
}
