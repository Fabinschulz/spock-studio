import { InputField, LinkButton } from '@/shared/components';

import { count } from '../../domain/knowledge-text';
import {
  isWholePeriod,
  MILESTONE_KINDS,
  MILESTONE_LABEL,
  MILESTONE_WARNING,
  monthLabel,
  withFrom,
  withTo,
  WHOLE_PERIOD,
  type Evolution,
  type MilestoneKind,
  type Period
} from '../../domain/brain/brain-series';
import styles from './brain.module.scss';

interface EvolutionProps {
  evolution: Evolution;
  /** O que a série cobre, dito antes dos números. */
  notes: readonly string[];
  period: Period;
  onPeriod: (period: Period) => void;
  /** Escolher um módulo o seleciona no mapa; módulo que o mapa não tem não vira botão. */
  selectable: (moduleId: string) => boolean;
  selectedModuleId: string | null;
  onSelectModule: (moduleId: string) => void;
  /** Leva o período mostrado para o mapa, que esmaece os módulos sem commit nele. Ausente sem mapa desenhado. */
  onViewInMap?: () => void;
}

const BAR = 14;
const CHART_HEIGHT = 96;
const ROW_HEIGHT = 18;
const SPARK_HEIGHT = 28;
const MIN_WIDTH = 280;

/** A largura de cada mês na escala: poucos meses engrossam a barra em vez de deixar o gráfico encostado num canto. */
const slotOf = (months: number, minWidth: number) => Math.max(BAR, Math.round(minWidth / Math.max(1, months)));

const commitsText = (n: number) => count(n, 'commit', 'commits');

function Bars({
  values,
  height,
  slot,
  label
}: {
  values: readonly number[];
  height: number;
  slot: number;
  label?: (at: number) => string;
}) {
  const max = Math.max(1, ...values);
  return (
    <>
      {values.map((value, at) => {
        const barHeight = value === 0 ? 0 : Math.max(2, Math.round((value / max) * (height - 4)));
        return (
          <rect key={at} x={at * slot + 1} y={height - barHeight} width={slot - 2} height={barHeight} rx={2}>
            {label ? <title>{label(at)}</title> : null}
          </rect>
        );
      })}
    </>
  );
}

function Timeline({ evolution }: { evolution: Evolution }) {
  const { axis, rows } = evolution;
  const slot = slotOf(axis.length, MIN_WIDTH);
  const width = axis.length * slot;
  const first = axis[0];
  const last = axis.at(-1);
  return (
    <div className={styles.timeline}>
      {evolution.hasCommits ? (
        <div>
          <p className={styles.timelineLabel}>Commits por mês</p>
          <svg
            className={styles.chart}
            viewBox={`0 0 ${width} ${CHART_HEIGHT}`}
            preserveAspectRatio="none"
            role="img"
            aria-label={`Commits por mês, ${commitsText(evolution.commitsInPeriod)} de ${monthLabel(first ?? '')} a ${monthLabel(last ?? '')}. Os números estão na tabela abaixo.`}
          >
            <g className={styles.bars}>
              <Bars
                values={rows.map((row) => row.commits)}
                height={CHART_HEIGHT}
                slot={slot}
                label={(at) => `${monthLabel(rows[at]?.month ?? '')}: ${commitsText(rows[at]?.commits ?? 0)}`}
              />
            </g>
          </svg>
        </div>
      ) : null}
      {MILESTONE_KINDS.map((kind) => (
        <MilestoneRow key={kind} kind={kind} evolution={evolution} />
      ))}
      {first !== undefined && last !== undefined ? (
        <p className={styles.axis}>
          <span>{monthLabel(first)}</span>
          <span>{count(axis.length, 'mês', 'meses')}</span>
          <span>{monthLabel(last)}</span>
        </p>
      ) : null}
    </div>
  );
}

function MilestoneRow({ kind, evolution }: { kind: MilestoneKind; evolution: Evolution }) {
  const total = evolution.milestoneTotals[kind];
  const max = Math.max(1, ...evolution.rows.map((row) => row.milestones[kind]));
  return (
    <div>
      <p className={styles.timelineLabel}>
        {MILESTONE_LABEL[kind]} <span className={styles.muted}>({total})</span>
      </p>
      <svg
        className={styles.chart}
        role="img"
        aria-label={`${MILESTONE_LABEL[kind]}: ${total} no período. Os números estão na tabela abaixo.`}
      >
        <g className={styles.marks}>
          {evolution.rows.map((row, at) => {
            const n = row.milestones[kind];
            if (n === 0) return null;
            const radius = 3 + Math.round((n / max) * 3);
            return (
              <circle
                key={row.month}
                cx={`${((at + 0.5) / evolution.rows.length) * 100}%`}
                cy={ROW_HEIGHT / 2}
                r={radius}
              >
                <title>{`${monthLabel(row.month)}: ${n}`}</title>
              </circle>
            );
          })}
        </g>
      </svg>
    </div>
  );
}

function PeriodPicker({
  evolution,
  period,
  onPeriod
}: Pick<EvolutionProps, 'period' | 'onPeriod'> & { evolution: Evolution }) {
  const { span } = evolution;
  if (span.length < 2) return null;
  const options = span.map((month) => (
    <option key={month} value={month}>
      {monthLabel(month)}
    </option>
  ));
  return (
    <div className={styles.period} role="group" aria-label="Período">
      <InputField
        select
        label="De"
        value={evolution.axis[0] ?? ''}
        onChange={(event) => onPeriod(withFrom(period, event.target.value))}
        slotProps={{ select: { native: true } }}
      >
        {options}
      </InputField>
      <InputField
        select
        label="até"
        value={evolution.axis.at(-1) ?? ''}
        onChange={(event) => onPeriod(withTo(period, event.target.value))}
        slotProps={{ select: { native: true } }}
      >
        {options}
      </InputField>
      {isWholePeriod(period) ? null : <LinkButton onClick={() => onPeriod(WHOLE_PERIOD)}>Mostrar tudo</LinkButton>}
    </div>
  );
}

function EvolutionTable({ evolution }: { evolution: Evolution }) {
  const { rows } = evolution;
  const totals = evolution.milestoneTotals;
  return (
    <details className={styles.evolutionTable} open>
      <summary>Os números, mês a mês</summary>
      <div className={styles.tableScroll}>
        <table className={styles.table} aria-label="Commits e marcos por mês">
          <thead>
            <tr>
              <th scope="col">Mês</th>
              <th scope="col" className={styles.numeric}>
                Commits
              </th>
              {MILESTONE_KINDS.map((kind) => (
                <th key={kind} scope="col" className={styles.numeric}>
                  {MILESTONE_LABEL[kind]}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {rows.map((row) => (
              <tr key={row.month}>
                <th scope="row">{monthLabel(row.month)}</th>
                <td className={styles.numeric}>{row.commits}</td>
                {MILESTONE_KINDS.map((kind) => (
                  <td key={kind} className={styles.numeric}>
                    {row.milestones[kind]}
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
          <tfoot>
            <tr>
              <th scope="row">Total</th>
              <td className={styles.numeric}>{evolution.commitsInPeriod}</td>
              {MILESTONE_KINDS.map((kind) => (
                <td key={kind} className={styles.numeric}>
                  {totals[kind]}
                </td>
              ))}
            </tr>
          </tfoot>
        </table>
      </div>
    </details>
  );
}

function ModuleList({
  evolution,
  selectable,
  selectedModuleId,
  onSelectModule
}: Pick<EvolutionProps, 'selectable' | 'selectedModuleId' | 'onSelectModule'> & { evolution: Evolution }) {
  const { modules, axis } = evolution;
  if (modules.length === 0) {
    return evolution.hasCommits ? (
      <p className={styles.counter}>Nenhum módulo do mapa teve commit neste período e com estes filtros.</p>
    ) : null;
  }
  const slot = slotOf(axis.length, MIN_WIDTH / 2);
  const width = axis.length * slot;
  return (
    <div className={styles.section}>
      <h3 className={styles.sectionTitle}>Módulos com mais commits no período</h3>
      <ul className={styles.moduleList}>
        {modules.map((module) => {
          const active = module.months.filter((value) => value > 0).length;
          return (
            <li key={module.id}>
              {selectable(module.id) ? (
                <button
                  type="button"
                  className={styles.rowButton}
                  aria-current={module.id === selectedModuleId ? 'true' : undefined}
                  onClick={() => onSelectModule(module.id)}
                >
                  {module.label}
                </button>
              ) : (
                <span>{module.label}</span>
              )}
              <span className={styles.muted}>
                {commitsText(module.total)} em {count(active, 'mês', 'meses')}
              </span>
              <svg
                className={styles.spark}
                viewBox={`0 0 ${width} ${SPARK_HEIGHT}`}
                preserveAspectRatio="none"
                aria-hidden="true"
              >
                <g className={styles.bars}>
                  <Bars
                    values={module.months}
                    height={SPARK_HEIGHT}
                    slot={slot}
                    label={(at) => `${monthLabel(axis[at] ?? '')}: ${commitsText(module.months[at] ?? 0)}`}
                  />
                </g>
              </svg>
            </li>
          );
        })}
      </ul>
      {evolution.modulesBeyond > 0 ? (
        <p className={styles.counter}>
          {count(evolution.modulesBeyond, 'outro módulo teve', 'outros módulos tiveram')} commits no período.
        </p>
      ) : null}
    </div>
  );
}

/**
 * A vista Evolução: commits por mês e os marcos que o projeto registrou, no mesmo eixo, com a tabela dos mesmos números sempre ao
 * alcance. É contagem, não medida de produtividade nem de saúde; o aviso de cobertura vem antes dos números.
 */
export function BrainEvolution({
  evolution,
  notes,
  period,
  onPeriod,
  selectable,
  selectedModuleId,
  onSelectModule,
  onViewInMap
}: EvolutionProps) {
  const hasMilestones = MILESTONE_KINDS.some((kind) => evolution.milestoneTotals[kind] > 0);
  return (
    <section className={styles.evolution} aria-label="Evolução do projeto">
      <p className={styles.counter}>
        Evolução do projeto: commits por mês e marcos registrados. É contagem, não mede produtividade nem a saúde do
        projeto.
      </p>
      {notes.map((note) => (
        <p key={note} className={styles.warning} role="status">
          {note}
        </p>
      ))}
      {evolution.milestonesOutside > 0 ? (
        <p className={styles.warning} role="status">
          {count(evolution.milestonesOutside, 'marco é mais antigo', 'marcos são mais antigos')} que os{' '}
          {evolution.span.length} meses mostrados e não aparece.
        </p>
      ) : null}
      {evolution.axis.length === 0 ? (
        <p className={styles.counter}>Ainda não há commits nem marcos com data para mostrar.</p>
      ) : (
        <>
          <PeriodPicker evolution={evolution} period={period} onPeriod={onPeriod} />
          {onViewInMap && evolution.hasCommits ? (
            <p className={styles.counter}>
              <LinkButton onClick={onViewInMap}>Ver no mapa</LinkButton> este período: os módulos sem commit nele ficam
              esmaecidos, e nada sai do mapa.
            </p>
          ) : null}
          <Timeline evolution={evolution} />
          {hasMilestones ? <p className={styles.counter}>{MILESTONE_WARNING}</p> : null}
          <ModuleList
            evolution={evolution}
            selectable={selectable}
            selectedModuleId={selectedModuleId}
            onSelectModule={onSelectModule}
          />
          <EvolutionTable evolution={evolution} />
        </>
      )}
    </section>
  );
}
