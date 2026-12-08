import { StatusChip } from '@/shared/components';
import type { SearchExecutionSummary } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';

import { formatMs, originLabel, outcomeInfo, queryText } from '../../domain/search-executions';
import styles from './search.module.scss';

interface SearchExecutionsTableProps {
  executions: readonly SearchExecutionSummary[];
  /** Quantas buscas estão guardadas ao todo: a lista pode trazer só as mais recentes. */
  stored: number;
  selectedId: string | null;
  onInspect: (id: string) => void;
}

/** As buscas guardadas, da mais nova para a mais antiga. Cada linha abre a inspeção da busca. */
export function SearchExecutionsTable({ executions, stored, selectedId, onInspect }: SearchExecutionsTableProps) {
  return (
    <div className={styles.block}>
      <h3 className={styles.blockTitle}>Buscas guardadas</h3>
      {/* eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex -- região rolável e rotulada: o foco é o que deixa rolar pelo teclado. */}
      <div className={styles.tableScroll} role="region" aria-label="Buscas guardadas" tabIndex={0}>
        <table className={styles.table}>
          <caption>
            {executions.length < stored
              ? `As ${executions.length} mais recentes das ${stored} guardadas, da mais nova para a mais antiga.`
              : 'Da mais nova para a mais antiga.'}{' '}
            O tempo é o total no motor, do pedido à resposta já conferida.
          </caption>
          <thead>
            <tr>
              <th scope="col">Quando</th>
              <th scope="col">Origem</th>
              <th scope="col">Consulta</th>
              <th scope="col">Desfecho</th>
              <th scope="col" className={styles.numeric}>
                Tempo
              </th>
              <th scope="col" className={styles.numeric}>
                Trechos entregues
              </th>
              <th scope="col">
                <span className="visually-hidden">Inspeção</span>
              </th>
            </tr>
          </thead>
          <tbody>
            {executions.map((execution) => {
              const outcome = outcomeInfo(execution.outcome);
              const when = formatEngineDate(execution.executedAt);
              const selected = execution.id === selectedId;
              return (
                <tr key={execution.id} data-selected={selected}>
                  <td className={styles.nowrap}>{when}</td>
                  <td>
                    {originLabel(execution.origin)}
                    {execution.client ? <span className={styles.muted}> · {execution.client}</span> : null}
                  </td>
                  <td className={styles.query}>
                    <span className={execution.query === null ? styles.muted : undefined}>{queryText(execution)}</span>
                    {execution.queryRedacted ? (
                      <>
                        {' '}
                        <StatusChip tone="warning">Segredo omitido</StatusChip>
                      </>
                    ) : null}
                  </td>
                  <td>
                    <StatusChip tone={outcome.tone}>{outcome.label}</StatusChip>
                  </td>
                  <td className={styles.numeric}>{formatMs(execution.durationMs)}</td>
                  <td className={styles.numeric}>
                    {execution.delivered} de {execution.retrieved}
                  </td>
                  <td>
                    <Button
                      type="button"
                      variant={selected ? 'contained' : 'outlined'}
                      size="small"
                      aria-pressed={selected}
                      aria-label={`Inspecionar a busca de ${when}: ${queryText(execution)}`}
                      onClick={() => onInspect(execution.id)}
                    >
                      Inspecionar
                    </Button>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </div>
  );
}
