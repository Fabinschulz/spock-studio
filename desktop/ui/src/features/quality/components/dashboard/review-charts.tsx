import { plural, themeColor } from '@/shared/utils';
import { Disclosure } from '@mariliz/ui-kit';
import { BarChart } from '@mui/x-charts/BarChart';
import { LineChart } from '@mui/x-charts/LineChart';
import type { CSSProperties, ReactNode } from 'react';

import {
  type CategoryCount,
  type CheckStatus,
  type CheckTotals,
  type EvolutionPoint,
  type SeverityCount
} from '../../domain/review-metrics';
import styles from '../../review-dashboard.module.scss';
import { SEVERITY } from '../findings/finding-list';

/**
 * Os gráficos da revisão. Cada um traz um resumo em texto no rótulo da figura e a mesma contagem em tabela: a cor nunca é o
 * único sinal, porque cada barra e cada trecho têm o nome e o número escritos.
 */

/** Cores do tema ativo: o escuro e o claro compartilham os mesmos tokens semânticos. */
function severityColor(severity: SeverityCount['severity']): string {
  switch (severity) {
    case 'critical':
      return themeColor('--tone-danger-fg', '#f2766e');
    case 'high':
      return themeColor('--tone-warning-fg', '#e9b44c');
    case 'medium':
      return themeColor('--tone-warning-fg', '#e9b44c');
    case 'low':
      return themeColor('--tone-info-fg', '#8cc8f0');
    case 'informational':
      return themeColor('--tone-neutral-fg', '#8f8f8f');
  }
}

function statusColor(status: CheckStatus): string {
  switch (status) {
    case 'approved':
      return themeColor('--tone-success-fg', '#7bd88f');
    case 'approved_with_warnings':
      return themeColor('--tone-warning-fg', '#e9b44c');
    case 'failed':
      return themeColor('--tone-danger-fg', '#f2766e');
    case 'inconclusive':
      return themeColor('--tone-info-fg', '#8cc8f0');
    case 'not_run':
      return themeColor('--tone-neutral-fg', '#8f8f8f');
  }
}

const STATUS_LABEL: Record<CheckStatus, string> = {
  approved: 'Aprovadas',
  approved_with_warnings: 'Aprovadas com ressalvas',
  failed: 'Reprovadas',
  inconclusive: 'Inconclusivas',
  not_run: 'Não executadas'
};

const chartAccent = () => themeColor('--tone-info-fg', '#8cc8f0');

const localeText = { a11yNoValue: 'sem valor', noData: 'Sem dados para exibir' };
const axisCount = (value: number | null): string => (value === null ? '' : value.toLocaleString('pt-BR'));

function Figure({ title, summary, children }: { title: string; summary: string; children: ReactNode }) {
  return (
    <div className={styles.block}>
      <h3 className={styles.subTitle}>{title}</h3>
      <figure className={styles.chart} aria-label={summary}>
        {children}
      </figure>
    </div>
  );
}

function CountTable({
  caption,
  head,
  rows
}: {
  caption: string;
  head: string;
  rows: readonly { key: string; label: string; count: number }[];
}) {
  return (
    <Disclosure summary="Ver em tabela">
      <div className={styles.tableScroll}>
        <table className={styles.table}>
          <caption>{caption}</caption>
          <thead>
            <tr>
              <th scope="col">{head}</th>
              <th scope="col" className={styles.numeric}>
                Achados
              </th>
            </tr>
          </thead>
          <tbody>
            {rows.map((row) => (
              <tr key={row.key}>
                <th scope="row">{row.label}</th>
                <td className={styles.numeric}>{row.count}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Disclosure>
  );
}

const listed = (items: readonly { label: string; count: number }[]) =>
  items.map((item) => `${item.label}: ${item.count}`).join('; ');

/** Quantos achados há em cada gravidade. As cinco aparecem sempre, inclusive as zeradas. */
export function SeverityChart({ counts }: { counts: readonly SeverityCount[] }) {
  const rows = counts.map((item) => ({
    key: item.severity,
    label: SEVERITY[item.severity].label,
    count: item.count
  }));
  const total = rows.reduce((sum, row) => sum + row.count, 0);
  if (total === 0) return <p className={styles.note}>Nenhum achado nesta revisão: não há gravidade para mostrar.</p>;
  const labels = rows.map((row) => row.label);

  return (
    <div className={styles.block}>
      <Figure title="Achados por gravidade" summary={`Achados por gravidade. ${listed(rows)}.`}>
        <BarChart
          layout="horizontal"
          height={210}
          localeText={localeText}
          hideLegend
          yAxis={[
            {
              scaleType: 'band',
              data: labels,
              valueFormatter: (label: string) => label,
              categoryGapRatio: 0.4,
              width: 88,
              colorMap: {
                type: 'ordinal',
                values: labels,
                colors: counts.map((item) => severityColor(item.severity))
              }
            }
          ]}
          xAxis={[{ min: 0, tickMinStep: 1, valueFormatter: axisCount }]}
          series={[
            {
              id: 'findings',
              label: 'Achados',
              data: rows.map((row) => row.count),
              barLabel: 'value',
              barLabelPlacement: 'outside'
            }
          ]}
          grid={{ vertical: true }}
        />
      </Figure>
      <CountTable caption="Achados por gravidade, do mais grave ao informativo." head="Gravidade" rows={rows} />
    </div>
  );
}

/** Em que categoria cada achado caiu. Só as categorias que têm achado. */
export function CategoryChart({ counts }: { counts: readonly CategoryCount[] }) {
  if (counts.length === 0) {
    return <p className={styles.note}>Nenhum achado nesta revisão: não há categoria para mostrar.</p>;
  }
  const rows = counts.map((item) => ({ key: item.category, label: item.label, count: item.count }));

  return (
    <div className={styles.block}>
      <Figure title="Achados por categoria" summary={`Achados por categoria. ${listed(rows)}.`}>
        <BarChart
          layout="horizontal"
          height={Math.max(150, rows.length * 38 + 60)}
          localeText={localeText}
          hideLegend
          yAxis={[
            {
              scaleType: 'band',
              data: rows.map((row) => row.label),
              valueFormatter: (label: string) => label,
              categoryGapRatio: 0.4,
              width: 120
            }
          ]}
          xAxis={[{ min: 0, tickMinStep: 1, valueFormatter: axisCount }]}
          series={[
            {
              id: 'findings',
              label: 'Achados',
              data: rows.map((row) => row.count),
              color: chartAccent(),
              barLabel: 'value',
              barLabelPlacement: 'outside'
            }
          ]}
          grid={{ vertical: true }}
        />
      </Figure>
      <CountTable caption="Achados por categoria, da mais cheia para a mais vazia." head="Categoria" rows={rows} />
    </div>
  );
}

const segmentColor = (status: CheckStatus): CSSProperties =>
  ({ '--segment-color': statusColor(status) }) as CSSProperties;

const STATUS_ORDER: readonly CheckStatus[] = [
  'approved',
  'approved_with_warnings',
  'failed',
  'inconclusive',
  'not_run'
];

function countOf(totals: CheckTotals, status: CheckStatus): number {
  switch (status) {
    case 'approved':
      return totals.approved;
    case 'approved_with_warnings':
      return totals.approvedWithWarnings;
    case 'failed':
      return totals.failed;
    case 'inconclusive':
      return totals.inconclusive;
    case 'not_run':
      return totals.notRun;
  }
}

/** Como as verificações terminaram. A barra é HTML: são poucas contagens inteiras, e a legenda diz cada uma por escrito. */
export function ChecksChart({ totals }: { totals: CheckTotals }) {
  if (totals.total === 0) return <p className={styles.note}>Nenhuma verificação nesta revisão.</p>;
  const parts = STATUS_ORDER.map((status) => ({ status, label: STATUS_LABEL[status], count: countOf(totals, status) }));
  const summary = `Verificações: ${listed(parts)}. Total de ${plural(totals.total, 'verificação', 'verificações')}.`;

  return (
    <div className={styles.block}>
      <h3 className={styles.subTitle}>Resultado das verificações</h3>
      <div className={styles.chart} role="img" aria-label={summary}>
        <ul className={styles.stacked} aria-hidden="true">
          {parts
            .filter((part) => part.count > 0)
            .map((part) => (
              <li
                key={part.status}
                className={styles.segment}
                style={{ ...segmentColor(part.status), flexGrow: part.count, flexBasis: 0 }}
              />
            ))}
        </ul>
      </div>
      <ul className={styles.legend} aria-label="Legenda das verificações">
        {parts.map((part) => (
          <li key={part.status} className={styles.legendItem} style={segmentColor(part.status)}>
            <span className={styles.swatch} aria-hidden="true" />
            <span>
              {part.label}: <strong>{part.count}</strong>
            </span>
          </li>
        ))}
      </ul>
    </div>
  );
}

const day = (iso: string) => new Date(iso).toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit' });
const dayAndTime = (iso: string) =>
  new Date(iso).toLocaleString('pt-BR', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' });

/** Problemas por revisão ao longo do tempo, só entre revisões do mesmo tipo. A tabela do histórico traz os mesmos números. */
export function EvolutionChart({ points }: { points: readonly EvolutionPoint[] }) {
  if (points.length < 2) return null;
  const labels = points.map((point) => dayAndTime(point.createdAt));
  const first = points[0]!;
  const last = points[points.length - 1]!;
  const summary = `Problemas encontrados em ${points.length} revisões comparáveis, de ${dayAndTime(first.createdAt)} a ${dayAndTime(last.createdAt)}: de ${first.problems} para ${last.problems}.`;

  return (
    <Figure title="Evolução dos problemas" summary={summary}>
      <LineChart
        height={220}
        localeText={localeText}
        xAxis={[
          {
            data: labels,
            scaleType: 'point',
            valueFormatter: (label: string, context: { location: string }) =>
              context.location === 'tick' ? day(points[labels.indexOf(label)]!.createdAt) : label
          }
        ]}
        yAxis={[{ min: 0, tickMinStep: 1, width: 40, valueFormatter: axisCount }]}
        series={[
          {
            id: 'problems',
            label: 'Problemas',
            data: points.map((point) => point.problems),
            color: chartAccent(),
            curve: 'linear',
            showMark: true
          },
          {
            id: 'confirmed',
            label: 'Confirmados',
            data: points.map((point) => point.confirmed),
            color: severityColor('critical'),
            curve: 'linear',
            showMark: true
          }
        ]}
        grid={{ horizontal: true }}
      />
    </Figure>
  );
}
