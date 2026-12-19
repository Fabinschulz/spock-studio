import type { DatabaseSchemaResult } from '@/shared/schema';
import { formatDataSize } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import { foreignKeysOf, indexesOf } from '../../domain/database-sql';
import styles from './structure-panel.module.scss';

type SchemaTable = DatabaseSchemaResult['tables'][number];

const rowsLabel = (rows: number | null) =>
  rows === null ? 'linhas desconhecidas' : `~${rows.toLocaleString('pt-BR')} ${rows === 1 ? 'linha' : 'linhas'}`;

const indexesLabel = (count: number) => `${count} ${count === 1 ? 'índice' : 'índices'}`;

interface StructurePanelProps {
  schema: DatabaseSchemaResult;
  onOpenTable: (table: string) => void;
}

/** O que o DBA confere por tabela: colunas, chaves, índices, tamanho e quantas linhas ela tem. */
export function StructurePanel({ schema, onOpenTable }: StructurePanelProps) {
  const [chosen, setChosen] = useState<string | null>(null);
  const table = schema.tables.find((item) => item.name === chosen) ?? schema.tables[0];
  if (!table) return null;

  return (
    <div className={styles.panel}>
      <ul className={styles.tables} aria-label="Tabelas do banco">
        {schema.tables.map((item) => (
          <li key={item.name}>
            <button
              type="button"
              className={styles.table}
              aria-current={item.name === table.name ? 'true' : undefined}
              onClick={() => setChosen(item.name)}
            >
              <span className={styles.tableName}>{item.name}</span>
              <span className={styles.tableMeta}>
                {rowsLabel(item.rowEstimate)}
                {item.sizeBytes !== null ? ` · ${formatDataSize(item.sizeBytes)}` : ''}
              </span>
            </button>
          </li>
        ))}
      </ul>
      <TableDetail key={table.name} schema={schema} table={table} onOpenTable={onOpenTable} />
    </div>
  );
}

function TableDetail({
  schema,
  table,
  onOpenTable
}: {
  schema: DatabaseSchemaResult;
  table: SchemaTable;
  onOpenTable: (table: string) => void;
}) {
  const indexes = indexesOf(schema, table.name);
  const foreignKeys = foreignKeysOf(schema);

  return (
    <section className={styles.detail} aria-label={`Estrutura de ${table.name}`}>
      <div className={styles.detailHead}>
        <div>
          <h3 className={styles.title}>{table.name}</h3>
          <p className={styles.summary}>
            {table.columns.length} {table.columns.length === 1 ? 'coluna' : 'colunas'} · {rowsLabel(table.rowEstimate)}
            {table.sizeBytes !== null ? ` · ${formatDataSize(table.sizeBytes)}` : ''} · {indexesLabel(indexes.length)}
          </p>
        </div>
        <Button type="button" variant="outlined" size="small" onClick={() => onOpenTable(table.name)}>
          Ver as primeiras linhas
        </Button>
      </div>

      <div>
        <h4 className={styles.heading}>Colunas</h4>
        <table className={styles.columns} aria-label={`Colunas de ${table.name}`}>
          <thead>
            <tr>
              <th scope="col">Coluna</th>
              <th scope="col">Tipo</th>
              <th scope="col">Aceita nulo</th>
              <th scope="col">Chave</th>
            </tr>
          </thead>
          <tbody>
            {table.columns.map((column) => {
              const target = foreignKeys.get(`${table.name}.${column.name}`);
              return (
                <tr key={column.name}>
                  <td className={styles.mono}>{column.name}</td>
                  <td>{column.type}</td>
                  <td>{column.nullable ? 'sim' : 'não'}</td>
                  <td>
                    {[column.primaryKey ? 'PK' : null, target ? `FK → ${target}` : null].filter(Boolean).join(' · ')}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>

      <div>
        <h4 className={styles.heading}>Índices</h4>
        {indexes.length > 0 ? (
          <ul className={styles.indexes} aria-label={`Índices de ${table.name}`}>
            {indexes.map((index) => (
              <li key={index.name}>
                <span className={styles.mono}>{index.name}</span> ({index.columns.join(', ')})
                {index.primary ? ' · chave primária' : index.unique ? ' · único' : ''}
              </li>
            ))}
          </ul>
        ) : (
          <p className={styles.hint}>Sem índices: consultas por qualquer coluna leem a tabela inteira.</p>
        )}
      </div>
    </section>
  );
}
