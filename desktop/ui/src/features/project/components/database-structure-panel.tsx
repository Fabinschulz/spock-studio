import { EmptyState, InlineNotice } from '@/shared/components';
import type { DatabaseSchemaResult, DatabaseView } from '@/shared/schema';
import { formatDataSize } from '@/shared/utils';

import { foreignKeysOf, indexesOf } from '../domain/database-sql';
import { NoDatabase } from './no-database';
import styles from './database-studio.module.scss';

interface DatabaseStructurePanelProps {
  selected: DatabaseView | null;
  onConfigure: () => void;
  schema: DatabaseSchemaResult | null;
  schemaBusy: boolean;
  onOpenTable: (table: string) => void;
}

const rowsLabel = (rows: number | null) =>
  rows === null ? 'linhas desconhecidas' : `~${rows.toLocaleString('pt-BR')} ${rows === 1 ? 'linha' : 'linhas'}`;

/** O que o DBA confere por tabela: colunas, chaves, índices, tamanho e quantas linhas ela tem. */
export function DatabaseStructurePanel({
  selected,
  onConfigure,
  schema,
  schemaBusy,
  onOpenTable
}: DatabaseStructurePanelProps) {
  if (!selected) return <NoDatabase onConfigure={onConfigure} />;
  if (!selected.configured) {
    return <InlineNotice tone="warning">Complete a configuração deste banco para ver a estrutura.</InlineNotice>;
  }
  if (!schema) return <EmptyState>{schemaBusy ? 'Lendo a estrutura…' : 'A estrutura ainda não foi lida.'}</EmptyState>;
  if (schema.tables.length === 0) return <EmptyState>Nenhuma tabela encontrada neste banco.</EmptyState>;

  const foreignKeys = foreignKeysOf(schema);

  return (
    <div className={styles.panel}>
      {schema.tables.map((table) => {
        const indexes = indexesOf(schema, table.name);
        return (
          <details key={table.name} className={styles.structure}>
            <summary>
              <span className={styles.tableName}>{table.name}</span>
              <span className={styles.structureMeta}>
                {rowsLabel(table.rowEstimate)}
                {table.sizeBytes !== null ? ` · ${formatDataSize(table.sizeBytes)}` : ''} · {indexes.length}{' '}
                {indexes.length === 1 ? 'índice' : 'índices'}
              </span>
            </summary>
            <div className={styles.structureBody}>
              <table className={styles.structureTable} aria-label={`Colunas de ${table.name}`}>
                <thead>
                  <tr>
                    <th>Coluna</th>
                    <th>Tipo</th>
                    <th>Aceita nulo</th>
                    <th>Chave</th>
                  </tr>
                </thead>
                <tbody>
                  {table.columns.map((column) => {
                    const target = foreignKeys.get(`${table.name}.${column.name}`);
                    return (
                      <tr key={column.name}>
                        <td className={styles.erColName}>{column.name}</td>
                        <td>{column.type}</td>
                        <td>{column.nullable ? 'sim' : 'não'}</td>
                        <td>
                          {[column.primaryKey ? 'PK' : null, target ? `FK → ${target}` : null]
                            .filter(Boolean)
                            .join(' · ')}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
              {indexes.length > 0 ? (
                <ul className={styles.indexList} aria-label={`Índices de ${table.name}`}>
                  {indexes.map((index) => (
                    <li key={index.name}>
                      <span className={styles.erColName}>{index.name}</span> ({index.columns.join(', ')})
                      {index.primary ? ' · chave primária' : index.unique ? ' · único' : ''}
                    </li>
                  ))}
                </ul>
              ) : (
                <p className={styles.hint}>Sem índices: consultas por qualquer coluna leem a tabela inteira.</p>
              )}
              <button type="button" className={styles.linkButton} onClick={() => onOpenTable(table.name)}>
                Ver as primeiras linhas
              </button>
            </div>
          </details>
        );
      })}
    </div>
  );
}
