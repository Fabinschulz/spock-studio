import { SearchField } from '@/shared/components';
import type { DatabaseSchemaResult, DatabaseView } from '@/shared/schema';
import { useState } from 'react';

import { engineLabel, formatDatabasesMeta, MAX_DECLARED_DATABASES } from '../domain/connection-form';
import { filterTables } from '../domain/database-sql';
import styles from './connection-explorer.module.scss';

/** A partir daqui a lista de tabelas ganha um campo de busca: abaixo disso ele só ocuparia espaço. */
const SEARCH_FROM = 8;

interface ConnectionExplorerProps {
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

/** As conexões do projeto e, sob a ativa, as tabelas dela: um clique abre as primeiras linhas. */
export function ConnectionExplorer({
  databases,
  activeId,
  onSelect,
  schema,
  schemaBusy,
  schemaError,
  activeTable,
  onOpenTable
}: ConnectionExplorerProps) {
  const [term, setTerm] = useState('');
  const tables = filterTables(schema?.tables ?? [], term);
  const full = databases.length >= MAX_DECLARED_DATABASES;
  const showTables = activeId !== null && (schema !== null || schemaBusy || schemaError !== null);

  return (
    <div className={styles.explorer}>
      <section className={styles.section} aria-label="Conexões do projeto">
        <div className={styles.head}>
          <h2 className={styles.label}>
            Conexões
            <span className={styles.count}>{databases.length}</span>
          </h2>
        </div>
        {databases.length === 0 ? (
          <p className={styles.hint}>{formatDatabasesMeta(0)} ligado a este projeto.</p>
        ) : (
          <ul className={styles.list}>
            {databases.map((database) => (
              <li key={database.id}>
                <button
                  type="button"
                  className={styles.item}
                  aria-pressed={database.id === activeId}
                  onClick={() => {
                    setTerm('');
                    onSelect(database.id);
                  }}
                >
                  <span
                    className={styles.dot}
                    data-state={database.configured ? 'ready' : 'incomplete'}
                    aria-hidden="true"
                  />
                  <span className={styles.names}>
                    <span className={styles.name}>{database.id}</span>
                    <span className={styles.engine}>{engineLabel(database.engine)}</span>
                  </span>
                  <span className="visually-hidden">{database.configured ? 'Pronto' : 'Incompleto'}</span>
                </button>
              </li>
            ))}
          </ul>
        )}
        {full ? <p className={styles.hint}>O projeto aceita até {MAX_DECLARED_DATABASES} bancos declarados.</p> : null}
      </section>

      {showTables ? (
        <section className={styles.section} aria-label={`Tabelas de ${activeId}`}>
          <div className={styles.head}>
            <h2 className={styles.label} aria-live="polite">
              {schemaBusy && !schema ? 'Lendo tabelas…' : 'Tabelas'}
              {schema ? <span className={styles.count}>{schema.tables.length}</span> : null}
            </h2>
          </div>
          {schemaError ? <p className={styles.error}>{schemaError}</p> : null}
          {(schema?.tables.length ?? 0) > SEARCH_FROM ? (
            <SearchField
              density="compact"
              label="Filtrar tabelas"
              placeholder="Filtrar tabelas"
              value={term}
              onChange={(event) => setTerm(event.target.value)}
            />
          ) : null}
          <ul className={styles.list}>
            {tables.map((table) => (
              <li key={table.name}>
                <button
                  type="button"
                  className={styles.table}
                  aria-current={table.name === activeTable ? 'true' : undefined}
                  title={`Ver as primeiras linhas de ${table.name}`}
                  onClick={() => onOpenTable(table.name)}
                >
                  <span className={styles.tableName}>{table.name}</span>
                  <span className={styles.columns}>{table.columns.length}</span>
                </button>
              </li>
            ))}
          </ul>
          {schema && tables.length === 0 && term ? <p className={styles.hint}>Nenhuma tabela com esse nome.</p> : null}
          {schema && schema.tables.length === 0 ? <p className={styles.hint}>Nenhuma tabela neste banco.</p> : null}
        </section>
      ) : null}
    </div>
  );
}
