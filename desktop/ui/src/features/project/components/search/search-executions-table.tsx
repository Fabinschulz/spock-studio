import { FilterChipRow, FilterToolbar, ScrollRegion, SearchField, StatusChip } from '@/shared/components';
import type { SearchExecutionSummary } from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';
import { Button, FilterChip } from '@mariliz/ui-kit';
import { useEffect, useMemo, useRef, useState } from 'react';

import {
  ALL,
  NO_FILTER,
  facetOptions,
  filterExecutions,
  isFiltering,
  listStatus,
  pageOf,
  withoutText,
  type ExecutionFilter
} from '../../domain/search/search-execution-list';
import { formatMs, originLabel, outcomeInfo, queryText } from '../../domain/search/search-executions';
import styles from './search.module.scss';

interface SearchExecutionsTableProps {
  executions: readonly SearchExecutionSummary[];
  /** Quantas buscas estão guardadas ao todo: a lista pode trazer só as mais recentes. */
  stored: number;
  selectedId: string | null;
  onInspect: (id: string) => void;
}

/**
 * As buscas guardadas, da mais nova para a mais antiga, com filtro por desfecho, origem e texto e uma página por vez. O
 * filtro vale para todas as buscas que a tela recebeu, não só para a página que está à vista. Cada linha abre a inspeção.
 */
export function SearchExecutionsTable({ executions, stored, selectedId, onInspect }: SearchExecutionsTableProps) {
  const [filter, setFilter] = useState<ExecutionFilter>(NO_FILTER);
  const [requestedPage, setRequestedPage] = useState(1);
  const filtering = isFiltering(filter);
  const filtered = useMemo(() => filterExecutions(executions, filter), [executions, filter]);
  const page = pageOf(filtered, requestedPage);
  const outcomes = useMemo(() => facetOptions(executions, filter, 'outcome'), [executions, filter]);
  const origins = useMemo(() => facetOptions(executions, filter, 'origin'), [executions, filter]);
  const noText = useMemo(() => withoutText(executions), [executions]);
  const previous = useRef<HTMLButtonElement>(null);
  const next = useRef<HTMLButtonElement>(null);
  const status = useRef<HTMLParagraphElement>(null);
  const paging = useRef(false);

  // Um botão que acaba de se desligar (última ou primeira página) solta o foco do teclado: ele passa ao outro botão, ou
  // ao texto da página, em vez de cair no início da tela.
  useEffect(() => {
    if (!paging.current) return;
    paging.current = false;
    // O foco que sobra num botão desligado, ou no corpo da página, não serve a ninguém.
    const active = document.activeElement;
    const lost = !active || active === document.body || (active instanceof HTMLButtonElement && active.disabled);
    if (!lost) return;
    (next.current && !next.current.disabled
      ? next.current
      : previous.current && !previous.current.disabled
        ? previous.current
        : status.current
    )?.focus();
  }, [page.page]);

  const change = (patch: Partial<ExecutionFilter>) => {
    setFilter((current) => ({ ...current, ...patch }));
    setRequestedPage(1);
  };
  const go = (target: number) => {
    paging.current = true;
    setRequestedPage(target);
  };

  return (
    <div className={styles.block}>
      <FilterToolbar
        layout="inline"
        search={
          <SearchField
            density="compact"
            label="Buscar no texto das consultas"
            placeholder="Buscar no texto da consulta"
            value={filter.text}
            onChange={(event) => change({ text: event.target.value })}
          />
        }
      >
        <FilterChipRow aria-label="Filtrar por desfecho">
          <FilterChip
            label="Todos"
            count={filterExecutions(executions, { ...filter, outcome: ALL }).length}
            selected={filter.outcome === ALL}
            onClick={() => change({ outcome: ALL })}
          />
          {outcomes.map((option) => (
            <FilterChip
              key={option.value}
              label={option.label}
              count={option.count}
              selected={filter.outcome === option.value}
              onClick={() => change({ outcome: option.value })}
            />
          ))}
        </FilterChipRow>
        <FilterChipRow aria-label="Filtrar por origem">
          <FilterChip
            label="Todas as origens"
            count={filterExecutions(executions, { ...filter, origin: ALL }).length}
            selected={filter.origin === ALL}
            onClick={() => change({ origin: ALL })}
          />
          {origins.map((option) => (
            <FilterChip
              key={option.value}
              label={option.label}
              count={option.count}
              selected={filter.origin === option.value}
              onClick={() => change({ origin: option.value })}
            />
          ))}
        </FilterChipRow>
      </FilterToolbar>
      {filter.text.trim() !== '' && noText > 0 ? (
        <p className={styles.note}>
          {plural(noText, 'busca guardada não tem', 'buscas guardadas não têm')} o texto da consulta (o projeto desligou
          essa guarda): {noText === 1 ? 'ela não aparece' : 'elas não aparecem'} em busca por texto.
        </p>
      ) : null}
      <p ref={status} tabIndex={-1} role="status" className={styles.note}>
        {listStatus(page, stored, filtering)}
      </p>
      {filtering ? (
        <div className={styles.settingsActions}>
          <Button
            type="button"
            variant="outlined"
            size="small"
            onClick={() => {
              setFilter(NO_FILTER);
              setRequestedPage(1);
            }}
          >
            Limpar filtros
          </Button>
        </div>
      ) : null}
      <ScrollRegion className={styles.tableScroll} label="Buscas guardadas">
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
            {page.items.map((execution) => {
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
      </ScrollRegion>
      {page.pages > 1 ? (
        <nav className={styles.pager} aria-label="Páginas das buscas guardadas">
          <Button
            ref={previous}
            type="button"
            variant="outlined"
            size="small"
            disabled={page.page <= 1}
            onClick={() => go(page.page - 1)}
          >
            Página anterior
          </Button>
          <span className={styles.note}>
            Página {page.page} de {page.pages}
          </span>
          <Button
            ref={next}
            type="button"
            variant="outlined"
            size="small"
            disabled={page.page >= page.pages}
            onClick={() => go(page.page + 1)}
          >
            Próxima página
          </Button>
        </nav>
      ) : null}
    </div>
  );
}
