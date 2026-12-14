import { SearchField, TreeView } from '@/shared/components';
import type { DatabaseSchemaResult, DatabaseView } from '@/shared/schema';
import { DatabaseIcon } from '@mariliz/ui-kit';
import { useMemo, useState } from 'react';

import { formatDatabasesMeta, MAX_DECLARED_DATABASES } from '../domain/connection-form';
import { filterTables } from '../domain/database-sql';
import { buildExplorerTree } from '../domain/explorer-tree';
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
  /** O projeto já tem id; sem ele o cadastro espera o Harness. */
  projectReady: boolean;
}

/**
 * As conexões do projeto numa árvore, como num cliente de banco: sob a ativa ficam as tabelas, e sob cada tabela as
 * colunas e os índices. Um clique numa tabela abre as primeiras linhas; a seta ao lado só abre e fecha.
 */
export function ConnectionExplorer({
  databases,
  activeId,
  onSelect,
  schema,
  schemaBusy,
  schemaError,
  activeTable,
  onOpenTable,
  projectReady
}: ConnectionExplorerProps) {
  const [term, setTerm] = useState('');
  const full = databases.length >= MAX_DECLARED_DATABASES;
  const nodes = useMemo(
    () =>
      buildExplorerTree({
        databases,
        activeId,
        schema,
        activeTable,
        term,
        onSelect: (id) => {
          setTerm('');
          onSelect(id);
        },
        onOpenTable
      }),
    [databases, activeId, schema, activeTable, term, onSelect, onOpenTable]
  );
  const tableCount = schema?.tables.length ?? 0;

  return (
    <div className={styles.explorer}>
      <div className={styles.head}>
        <h2 className={styles.label}>
          Conexões
          <span className={styles.count}>{databases.length}</span>
        </h2>
      </div>

      {tableCount > SEARCH_FROM ? (
        <SearchField
          density="compact"
          label="Filtrar tabelas"
          placeholder="Filtrar tabelas"
          value={term}
          onChange={(event) => setTerm(event.target.value)}
        />
      ) : null}

      {databases.length === 0 ? (
        <div className={styles.empty}>
          <span className={styles.emptyIcon} aria-hidden="true">
            <DatabaseIcon fontSize="inherit" />
          </span>
          <p className={styles.hint}>{formatDatabasesMeta(0)} ligado a este projeto.</p>
          <p className={styles.hint}>
            {projectReady
              ? 'Use "Novo banco" para ligar o primeiro.'
              : 'O cadastro abre depois de configurar o projeto.'}
          </p>
        </div>
      ) : (
        <TreeView label="Conexões do projeto" nodes={nodes} />
      )}

      {activeId !== null && schemaBusy && !schema ? (
        <p className={styles.hint} role="status">
          Lendo tabelas…
        </p>
      ) : null}
      {schemaError ? <p className={styles.error}>{schemaError}</p> : null}
      {schema && tableCount === 0 ? <p className={styles.hint}>Nenhuma tabela neste banco.</p> : null}
      {schema && tableCount > 0 && term && filterTables(schema.tables, term).length === 0 ? (
        <p className={styles.hint}>Nenhuma tabela com esse nome.</p>
      ) : null}
      {full ? <p className={styles.hint}>O projeto aceita até {MAX_DECLARED_DATABASES} bancos declarados.</p> : null}
    </div>
  );
}
