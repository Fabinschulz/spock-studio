import { StatusChip } from '@/shared/components';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useMemo, useState } from 'react';

import { INDEXING_LABEL, STATUS_LABEL, type BrainRow, type BrainRowStatus } from '../../domain/brain/brain-table';
import { CATEGORY_LABEL } from '../../domain/brain/brain-text';
import styles from './brain.module.scss';

type SortKey = 'name' | 'category' | 'module' | 'status' | 'relations' | 'indexedAt' | 'indexing';
type Direction = 'asc' | 'desc';

interface TableProps {
  rows: readonly BrainRow[];
  selectedId: string | null;
  onSelect: (id: string) => void;
  /** Ausente quando a máquina não desenha o mapa: sem canvas, não há para onde ir. */
  onViewInMap?: (id: string) => void;
}

const PAGE_SIZE = 25;
const COLUMNS: readonly { key: SortKey; label: string; numeric?: boolean }[] = [
  { key: 'name', label: 'Nome' },
  { key: 'category', label: 'Categoria' },
  { key: 'module', label: 'Módulo' },
  { key: 'status', label: 'Estado' },
  { key: 'relations', label: 'Relações', numeric: true },
  { key: 'indexedAt', label: 'Atualizado' },
  { key: 'indexing', label: 'Índice' }
];

const STATUS_RANK: Record<BrainRowStatus, number> = { outdated: 0, gap: 1, ok: 2 };
const STATUS_TONE = { ok: 'success', gap: 'warning', outdated: 'warning' } as const;
const collator = new Intl.Collator('pt-BR', { numeric: true, sensitivity: 'base' });

function compare(a: BrainRow, b: BrainRow, key: SortKey): number {
  switch (key) {
    case 'relations':
      return a.relations - b.relations;
    case 'status':
      return STATUS_RANK[a.status] - STATUS_RANK[b.status];
    case 'indexedAt':
      // Datas ISO ordenam como texto; quem nunca foi lido tem texto vazio e fica junto, no começo da ordem crescente.
      return (a.indexedAt ?? '').localeCompare(b.indexedAt ?? '');
    case 'category':
      return collator.compare(CATEGORY_LABEL[a.category], CATEGORY_LABEL[b.category]);
    case 'indexing':
      return collator.compare(a.indexing ?? '', b.indexing ?? '');
    default:
      return collator.compare(a[key], b[key]);
  }
}

/**
 * Os itens do mapa como tabela: o que passa na busca e nos filtros, com ordenação por coluna e páginas. É a mesma seleção da
 * lista e do desenho, então trocar de visão não perde a busca, o filtro nem o item escolhido.
 */
export function BrainTable({ rows, selectedId, onSelect, onViewInMap }: TableProps) {
  const [sort, setSort] = useState<{ key: SortKey; direction: Direction }>({ key: 'name', direction: 'asc' });
  const [requestedPage, setRequestedPage] = useState(0);

  const sorted = useMemo(() => {
    const factor = sort.direction === 'asc' ? 1 : -1;
    return [...rows].sort((a, b) => compare(a, b, sort.key) * factor || collator.compare(a.name, b.name));
  }, [rows, sort]);

  const pages = Math.max(1, Math.ceil(sorted.length / PAGE_SIZE));
  const page = Math.min(requestedPage, pages - 1);
  const shown = sorted.slice(page * PAGE_SIZE, (page + 1) * PAGE_SIZE);

  if (rows.length === 0) {
    return <p className={styles.counter}>Nenhum item passa pela busca e pelos filtros.</p>;
  }

  const ariaSort = (key: SortKey) =>
    sort.key === key ? (sort.direction === 'asc' ? ('ascending' as const) : ('descending' as const)) : undefined;

  return (
    <div className={styles.tableWrap}>
      <div className={styles.tableScroll}>
        <table className={styles.table} aria-label="Itens do mapa do projeto, como tabela">
          <thead>
            <tr>
              {COLUMNS.map((column) => (
                <th
                  key={column.key}
                  scope="col"
                  aria-sort={ariaSort(column.key)}
                  className={column.numeric ? styles.numeric : undefined}
                >
                  <button
                    type="button"
                    className={styles.sortButton}
                    onClick={() => {
                      setSort({
                        key: column.key,
                        direction: sort.key === column.key && sort.direction === 'asc' ? 'desc' : 'asc'
                      });
                      setRequestedPage(0);
                    }}
                  >
                    {column.label}
                    <span className={styles.sortMark} aria-hidden="true">
                      {sort.key === column.key ? (sort.direction === 'asc' ? '↑' : '↓') : ''}
                    </span>
                  </button>
                </th>
              ))}
              <th scope="col">
                <span className="visually-hidden">Ações</span>
              </th>
            </tr>
          </thead>
          <tbody>
            {shown.map((row) => (
              <tr key={row.id} data-selected={row.id === selectedId}>
                <th scope="row" className={styles.nameCell}>
                  <button
                    type="button"
                    className={styles.rowButton}
                    aria-current={row.id === selectedId ? 'true' : undefined}
                    onClick={() => onSelect(row.id)}
                  >
                    {row.name}
                  </button>
                </th>
                <td>{CATEGORY_LABEL[row.category]}</td>
                <td className={styles.mono}>{row.module || '-'}</td>
                <td>
                  <StatusChip tone={STATUS_TONE[row.status]}>{STATUS_LABEL[row.status]}</StatusChip>
                </td>
                <td className={styles.numeric}>{row.relations}</td>
                <td>{row.indexedAt ? formatEngineDate(row.indexedAt) : '-'}</td>
                <td>{row.indexing ? INDEXING_LABEL[row.indexing] : '-'}</td>
                <td>
                  {onViewInMap ? (
                    <Button
                      type="button"
                      variant="text"
                      size="small"
                      aria-label={`Ver ${row.name} no mapa`}
                      onClick={() => onViewInMap(row.id)}
                    >
                      Ver no mapa
                    </Button>
                  ) : null}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <div className={styles.pager}>
        <span role="status">
          {sorted.length === 0 ? '0' : `${page * PAGE_SIZE + 1} a ${page * PAGE_SIZE + shown.length}`} de{' '}
          {sorted.length}
        </span>
        <Button
          type="button"
          variant="outlined"
          size="small"
          disabled={page === 0}
          onClick={() => setRequestedPage(page - 1)}
        >
          Anterior
        </Button>
        <Button
          type="button"
          variant="outlined"
          size="small"
          disabled={page >= pages - 1}
          onClick={() => setRequestedPage(page + 1)}
        >
          Próxima
        </Button>
      </div>
    </div>
  );
}
