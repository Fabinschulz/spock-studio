import { ScrollRegion, StatusGlyph } from '@/shared/components';
import type { RunDuration, RunItem } from '@/shared/schema';
import { formatEngineDate, runKindLabel } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useState, type KeyboardEvent } from 'react';

import { EFFECT_LABEL, runEffect } from '../../domain/run-effect';
import { estimateFor, formatEstimate } from '../../domain/run-estimate';
import { displayState, stateGlyph } from '../../domain/run-labels';
import {
  formatDuration,
  formatRelativeWhen,
  formatTokens,
  isRunningRun,
  NO_DATA,
  runDurationMs
} from '../../domain/run-time';
import type { RunSortColumn, SortDirection } from '../../domain/runs-view';
import { RunVerdictChip } from './run-verdict-chip';
import styles from './runs-table.module.scss';

/** Teto de linhas na tela; o resto entra de `ROW_STEP` em `ROW_STEP` por "Ver mais". */
export const ROW_CAP = 30;
const ROW_STEP = 30;

const COLUMNS: { id: RunSortColumn; label: string; numeric?: boolean }[] = [
  { id: 'state', label: 'Estado' },
  { id: 'what', label: 'O quê' },
  { id: 'when', label: 'Quando' },
  { id: 'duration', label: 'Duração', numeric: true },
  { id: 'effect', label: 'Efeito' },
  { id: 'tokens', label: 'Tokens', numeric: true }
];

const SORT_LABEL: Record<RunSortColumn, string> = {
  state: 'estado',
  what: 'tipo',
  when: 'quando',
  duration: 'duração',
  effect: 'efeito',
  tokens: 'tokens'
};

interface RunsTableProps {
  /** Já filtradas e ordenadas. */
  runs: readonly RunItem[];
  showProject: boolean;
  sort: RunSortColumn;
  direction: SortDirection;
  now: number;
  /** Tempo típico por projeto e tipo, só para as linhas em andamento. */
  durations: readonly RunDuration[];
  onSort: (column: RunSortColumn) => void;
  onOpen: (run: RunItem) => void;
}

/** A lista de execuções: uma linha por execução, com a ordem à escolha de quem olha. Abrir uma linha só lê. */
export function RunsTable({ runs, showProject, sort, direction, now, durations, onSort, onOpen }: RunsTableProps) {
  const [visible, setVisible] = useState(ROW_CAP);
  const shown = runs.slice(0, visible);
  const remaining = runs.length - shown.length;

  return (
    <>
      <ScrollRegion className={styles.scroll} label="Tabela de execuções">
        <table className={styles.table}>
          <caption className="visually-hidden">
            Execuções, ordenadas por {SORT_LABEL[sort]}, {direction === 'asc' ? 'crescente' : 'decrescente'}. As que
            estão em andamento ficam no topo.
          </caption>
          <thead>
            <tr>
              {COLUMNS.map((column) => {
                const active = sort === column.id;
                return (
                  <th
                    key={column.id}
                    scope="col"
                    className={column.numeric ? styles.numeric : undefined}
                    aria-sort={active ? (direction === 'asc' ? 'ascending' : 'descending') : undefined}
                  >
                    <button type="button" className={styles.sortButton} onClick={() => onSort(column.id)}>
                      {column.label}
                      <span aria-hidden="true" className={styles.sortMark}>
                        {active ? (direction === 'asc' ? '▲' : '▼') : ''}
                      </span>
                    </button>
                  </th>
                );
              })}
              <th scope="col">Veredito</th>
            </tr>
          </thead>
          <tbody>
            {shown.map((run) => (
              <RunRow
                key={run.runId}
                run={run}
                showProject={showProject}
                now={now}
                durations={durations}
                onOpen={onOpen}
              />
            ))}
          </tbody>
        </table>
      </ScrollRegion>
      <p className={styles.note}>
        O veredito cobre só execuções de aplicar mudanças (revisão de código) e de workflow (avaliação por modelo).
        Trabalho feito por um agente pela IDE ou pelo MCP não aparece aqui.
      </p>
      {remaining > 0 ? (
        <div className={styles.more}>
          <span className={styles.note}>
            {shown.length} de {runs.length} execuções na tela.
          </span>
          <Button type="button" variant="outlined" size="small" onClick={() => setVisible(visible + ROW_STEP)}>
            Ver mais {Math.min(remaining, ROW_STEP)}
          </Button>
        </div>
      ) : null}
    </>
  );
}

/** ↑↓ andam entre as linhas, Home e End vão às pontas; Enter e Espaço abrem pelo próprio botão. */
function moveFocus(event: KeyboardEvent<HTMLButtonElement>) {
  const step = { ArrowDown: 1, ArrowUp: -1, Home: -Infinity, End: Infinity }[event.key];
  if (step === undefined) return;
  const buttons = [...(event.currentTarget.closest('tbody')?.querySelectorAll<HTMLButtonElement>('button') ?? [])];
  const index = buttons.indexOf(event.currentTarget);
  const target = buttons[Math.min(buttons.length - 1, Math.max(0, index + step))];
  if (!target) return;
  event.preventDefault();
  target.focus();
}

function RunRow({
  run,
  showProject,
  now,
  durations,
  onOpen
}: {
  run: RunItem;
  showProject: boolean;
  now: number;
  durations: readonly RunDuration[];
  onOpen: (run: RunItem) => void;
}) {
  const left = run.state === 'completed_with_limitations' ? run.notApplied + run.pending : 0;
  const duration = runDurationMs(run, now);
  const estimate = estimateFor(run, durations);
  const effect = runEffect(run);
  // O foco vai para o botão da linha antes de abrir: ao fechar o painel, é para ele que o foco volta.
  const open = (row: HTMLTableRowElement) => {
    row.querySelector('button')?.focus();
    onOpen(run);
  };
  const context = [showProject ? run.projectName : null, run.routineName ?? null].filter(Boolean).join(' · ');
  return (
    // O clique na linha é atalho do mouse; o botão da linha é a via do teclado e do leitor de tela.
    <tr className={styles.row} onClick={(event) => open(event.currentTarget)}>
      <td>
        <span className={styles.state}>
          <span aria-hidden="true" className={styles.glyph}>
            <StatusGlyph state={stateGlyph(run)} />
          </span>
          {displayState(run)}
          {left > 0 ? (
            <span className={styles.muted}> · {left === 1 ? '1 item de fora' : `${left} itens de fora`}</span>
          ) : null}
        </span>
      </td>
      <th scope="row">
        <button type="button" className={styles.open} aria-haspopup="dialog" onKeyDown={moveFocus}>
          {runKindLabel(run.kind)}
        </button>
        {context ? <span className={styles.muted}>{context}</span> : null}
      </th>
      <td className={styles.nowrap}>
        <time dateTime={run.startedAt} title={formatEngineDate(run.startedAt, now)}>
          {formatRelativeWhen(run.startedAt, now)}
        </time>
      </td>
      <td className={styles.numeric} title={isRunningRun(run) ? 'Tempo decorrido; ainda em andamento' : undefined}>
        {duration === null ? NO_DATA : formatDuration(duration)}
        {estimate === null ? null : <span className={styles.estimate}>{formatEstimate(estimate)}</span>}
      </td>
      <td>{effect === null ? NO_DATA : EFFECT_LABEL[effect]}</td>
      <td className={styles.numeric}>{formatTokens(run.tokens)}</td>
      <td>
        <RunVerdictChip run={run} />
      </td>
    </tr>
  );
}
