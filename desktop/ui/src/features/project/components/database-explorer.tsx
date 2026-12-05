import { EmptyState, StatusChip } from '@/shared/components';
import type { DatabaseSchemaResult, DatabaseView } from '@/shared/schema';
import { useState } from 'react';

import { formatDatabasesMeta } from '../domain/catalog-filter';
import { filterTables } from '../domain/database-sql';
import styles from './database-studio.module.scss';

interface DatabaseExplorerProps {
  databases: readonly DatabaseView[];
  activeId: string | null;
  onSelect: (id: string) => void;
  /** As tabelas do banco ativo; nulo enquanto o esquema não chegou. */
  schema: DatabaseSchemaResult | null;
  schemaBusy: boolean;
  schemaError: string | null;
  activeTable: string | null;
  onOpenTable: (table: string) => void;
}

/** Os bancos do projeto e, sob o ativo, as tabelas dele: um clique abre as primeiras linhas. */
export function DatabaseExplorer({
  databases,
  activeId,
  onSelect,
  schema,
  schemaBusy,
  schemaError,
  activeTable,
  onOpenTable
}: DatabaseExplorerProps) {
  const [term, setTerm] = useState('');
  const tables = filterTables(schema?.tables ?? [], term);

  return (
    <aside className={styles.explorer} aria-label="Bancos do projeto">
      <p className={styles.explorerMeta}>{formatDatabasesMeta(databases.length)}</p>
      {databases.length === 0 ? (
        <EmptyState title="Nenhum banco">Abra Configurar para cadastrar um banco de leitura.</EmptyState>
      ) : (
        <ul className={styles.explorerList}>
          {databases.map((database) => (
            <li key={database.id}>
              <button
                type="button"
                className={styles.explorerItem}
                data-selected={database.id === activeId || undefined}
                aria-pressed={database.id === activeId}
                onClick={() => {
                  setTerm('');
                  onSelect(database.id);
                }}
              >
                <span className={styles.explorerTitle}>{database.id}</span>
                <span className={styles.explorerSub}>{database.engine}</span>
                <StatusChip tone={database.configured ? 'success' : 'warning'}>
                  {database.configured ? 'Pronto' : 'Incompleto'}
                </StatusChip>
              </button>
            </li>
          ))}
        </ul>
      )}

      {activeId && (schema || schemaBusy || schemaError) ? (
        <section className={styles.tables} aria-label={`Tabelas de ${activeId}`}>
          <p className={styles.explorerMeta} aria-live="polite">
            {schemaBusy && !schema ? 'Lendo tabelas…' : `${schema?.tables.length ?? 0} tabelas`}
          </p>
          {schemaError ? <p className={styles.tablesError}>{schemaError}</p> : null}
          {(schema?.tables.length ?? 0) > 8 ? (
            <input
              type="search"
              className={styles.tablesFilter}
              aria-label="Filtrar tabelas"
              placeholder="Filtrar tabelas"
              value={term}
              onChange={(event) => setTerm(event.target.value)}
            />
          ) : null}
          <ul className={styles.tablesList}>
            {tables.map((table) => (
              <li key={table.name}>
                <button
                  type="button"
                  className={styles.tableItem}
                  aria-current={table.name === activeTable ? 'true' : undefined}
                  title={`Ver as primeiras linhas de ${table.name}`}
                  onClick={() => onOpenTable(table.name)}
                >
                  <span className={styles.tableName}>{table.name}</span>
                  <span className={styles.tableCols}>{table.columns.length}</span>
                </button>
              </li>
            ))}
          </ul>
          {schema && tables.length === 0 && term ? (
            <p className={styles.explorerMeta}>Nenhuma tabela com esse nome.</p>
          ) : null}
        </section>
      ) : null}
    </aside>
  );
}
