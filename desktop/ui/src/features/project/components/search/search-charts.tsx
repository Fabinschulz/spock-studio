import type { SearchSummary, SearchTrace, SearchTraceResult, SearchTraceRound } from '@/shared/schema';
import { Disclosure } from '@mariliz/ui-kit';
import { BarChart, barClasses } from '@mui/x-charts/BarChart';
import { ChartsReferenceLine } from '@mui/x-charts/ChartsReferenceLine';
import { LineChart } from '@mui/x-charts/LineChart';
import type { CSSProperties, ReactNode } from 'react';

import {
  CHART_COLOR,
  channelCounts,
  compositionSummary,
  curveSummary,
  daySeries,
  durationSummary,
  funnelStages,
  funnelSummary,
  measuredDays,
  scoreComposition,
  scoreCurve,
  scorePartLabel,
  volumeSummary
} from '../../domain/search-charts';
import { formatDay, formatMs, formatScore, type ChannelKey } from '../../domain/search-executions';
import styles from './search.module.scss';

/**
 * Os gráficos da área Busca. Cada um vem com os mesmos números em tabela logo depois e com um resumo em texto no rótulo da
 * figura; a cor nunca é o único sinal (há legenda, rótulo ou forma do ponto). O funil e os resultados por canal são HTML:
 * poucas contagens inteiras não pedem eixo nem escala.
 */

// O que a navegação por teclado anuncia num ponto sem valor. O resto do anúncio sai dos rótulos e formatadores de cada gráfico.
const localeText = { a11yNoValue: 'sem valor', noData: 'Sem dados para exibir' };

// No eixo a nota aparece com as casas que o passo da escala pede; na dica e na tabela, com as 6 do índice.
const axisScore = (value: number | null): string =>
  value === null ? '' : value.toLocaleString('pt-BR', { maximumFractionDigits: 4 });

const axisCount = (value: number | null): string => (value === null ? '' : value.toLocaleString('pt-BR'));

// O eixo com título precisa de altura para os dois: com a altura padrão a biblioteca esconde os números das marcas.
const LABELED_AXIS = 56;

// Um fio da cor da superfície separa os segmentos empilhados, para a divisa não depender só da troca de cor.
const SEGMENT_GAP = { [`& .${barClasses.element}`]: { stroke: 'var(--color-surface)', strokeWidth: 2 } };

/** Marca em todo ponto quando são poucos; quando são muitos, só no ponto isolado entre dias sem valor, que sem ela sumiria. */
const markFor =
  (data: readonly (number | null)[], few: boolean) =>
  ({ index }: { index: number }): boolean =>
    few || ((data[index - 1] ?? null) === null && (data[index + 1] ?? null) === null);

const TALL_TABLE = `${styles.tableScroll} ${styles.tableTall}`;

const barColor = (color: string): CSSProperties => ({ '--bar-color': color }) as CSSProperties;

function Figure({ summary, children }: { summary: string; children: ReactNode }) {
  return (
    <figure className={styles.chart} aria-label={summary}>
      {children}
    </figure>
  );
}

/** O funil de uma rodada: quantos candidatos seguem depois de cada etapa. A tabela da rodada vem logo abaixo. */
export function FunnelChart({ round }: { round: SearchTraceRound }) {
  const stages = funnelStages(round);
  if (stages === null) {
    return (
      <p className={styles.note}>
        As contagens desta rodada não fecham entre si no rastro, então o funil não foi desenhado. Elas estão na tabela.
      </p>
    );
  }
  const max = Math.max(1, ...stages.map((stage) => stage.value));
  return (
    <div className={styles.chart} role="img" aria-label={funnelSummary(stages)}>
      <ol className={styles.bars}>
        {stages.map((stage) => (
          <li key={stage.label} className={styles.barRow}>
            <span className={styles.barLabel}>{stage.label}</span>
            <span className={styles.barTrack}>
              <span
                className={styles.bar}
                data-empty={stage.value === 0}
                style={{ ...barColor(CHART_COLOR[stage.tone]), inlineSize: `${(stage.value / max) * 100}%` }}
              />
            </span>
            <span className={styles.barValue}>{stage.value}</span>
            <span className={styles.barChange}>{stage.change ?? ''}</span>
          </li>
        ))}
      </ol>
    </div>
  );
}

const CHANNEL_COLOR: Record<ChannelKey, string> = {
  lexical: CHART_COLOR.lexical,
  symbol: CHART_COLOR.symbol,
  both: CHART_COLOR.neutral,
  map: CHART_COLOR.map,
  unknown: CHART_COLOR.neutral
};

/** De qual canal veio cada resultado. A tabela é o gráfico: a barra só repete, em desenho, o número da linha. */
export function ChannelCounts({ results }: { results: readonly SearchTraceResult[] }) {
  const counts = channelCounts(results);
  const max = Math.max(1, ...counts.map((item) => item.count));
  return (
    <div className={styles.tableScroll}>
      <table className={styles.table}>
        <caption>
          De onde vieram os resultados desta busca. "Lexical e símbolos" é o trecho que os dois canais acharam.
        </caption>
        <thead>
          <tr>
            <th scope="col">Canal</th>
            <th scope="col" className={styles.numeric}>
              Resultados
            </th>
            <td aria-hidden="true" />
          </tr>
        </thead>
        <tbody>
          {counts.map((item) => (
            <tr key={item.key}>
              <th scope="row">{item.label}</th>
              <td className={styles.numeric}>{item.count}</td>
              <td className={styles.barCell} aria-hidden="true">
                <span className={styles.barTrack}>
                  <span
                    className={styles.bar}
                    data-empty={item.count === 0}
                    style={{ ...barColor(CHANNEL_COLOR[item.key]), inlineSize: `${(item.count / max) * 100}%` }}
                  />
                </span>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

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
      {/* eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex -- região rolável e rotulada: o foco é o que deixa rolar pelo teclado. */}
      <div className={styles.tableScroll} role="region" aria-label="Parcelas da nota por resultado" tabIndex={0}>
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
      </div>
      {skippedNote}
    </>
  );
}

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
        {/* eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex -- região rolável e rotulada: o foco é o que deixa rolar pelo teclado. */}
        <div className={TALL_TABLE} role="region" aria-label="Notas dos candidatos" tabIndex={0}>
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
        </div>
      </Disclosure>
    </>
  );
}

const shortDay = (day: string): string => formatDay(day).slice(0, 5);

const dayAxis = (days: readonly string[]) => ({
  data: [...days],
  scaleType: 'point' as const,
  valueFormatter: (day: string, context: { location: string }) =>
    context.location === 'tick' ? shortDay(day) : formatDay(day)
});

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
