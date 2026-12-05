import type { TreeNode } from '@/shared/components';
import type { DatabaseSchemaResult, DatabaseView } from '@/shared/schema';

import { engineLabel } from './connection-form';
import { filterTables, indexesOf } from './database-sql';

interface ExplorerTreeInput {
  databases: readonly DatabaseView[];
  activeId: string | null;
  /** As tabelas do banco ativo; nulo enquanto o esquema não chegou. */
  schema: DatabaseSchemaResult | null;
  activeTable: string | null;
  /** O filtro de tabelas digitado na busca da lista. */
  term: string;
  onSelect: (id: string) => void;
  onOpenTable: (table: string) => void;
}

const count = (items: number, one: string, many: string) => `${items} ${items === 1 ? one : many}`;

function describeIndex(index: DatabaseSchemaResult['indexes'][number]): string {
  const kind = index.primary ? 'chave primária' : index.unique ? 'único' : '';
  return `(${index.columns.join(', ')})${kind ? ` · ${kind}` : ''}`;
}

function tableNode(
  table: DatabaseSchemaResult['tables'][number],
  schema: DatabaseSchemaResult,
  activeTable: string | null,
  onOpenTable: (table: string) => void
): TreeNode {
  const indexes = indexesOf(schema, table.name);
  const groups: TreeNode[] = [
    {
      id: `columns:${table.name}`,
      label: 'Colunas',
      detail: String(table.columns.length),
      groupLabel: `Colunas de ${table.name}`,
      children: table.columns.map((column) => ({
        id: `column:${table.name}:${column.name}`,
        label: column.name,
        mono: true,
        detail: `${column.type}${column.nullable ? '' : ' · obrigatório'}`,
        marker: column.primaryKey ? ('key' as const) : undefined,
        srDetail: column.primaryKey ? 'chave primária' : undefined
      }))
    }
  ];
  if (indexes.length > 0) {
    groups.push({
      id: `indexes:${table.name}`,
      label: 'Índices',
      detail: String(indexes.length),
      groupLabel: `Índices de ${table.name}`,
      children: indexes.map((index) => ({
        id: `index:${table.name}:${index.name}`,
        label: index.name,
        mono: true,
        detail: describeIndex(index)
      }))
    });
  }
  return {
    id: `table:${table.name}`,
    label: table.name,
    mono: true,
    detail: count(table.columns.length, 'coluna', 'colunas'),
    title: `Ver as primeiras linhas de ${table.name}`,
    selected: table.name === activeTable,
    children: groups,
    onActivate: () => onOpenTable(table.name)
  };
}

/**
 * A árvore de conexões como num cliente de banco: cada conexão do projeto e, sob a ativa, as tabelas, e sob cada tabela as
 * colunas e os índices. Só o banco ativo tem o esquema lido, então as outras conexões abrem trazendo-o (`lazy`).
 */
export function buildExplorerTree({
  databases,
  activeId,
  schema,
  activeTable,
  term,
  onSelect,
  onOpenTable
}: ExplorerTreeInput): TreeNode[] {
  return databases.map((database) => {
    const active = database.id === activeId;
    const connection: TreeNode = {
      id: `connection:${database.id}`,
      label: database.id,
      detail: engineLabel(database.engine),
      marker: database.configured ? 'ready' : 'incomplete',
      srDetail: database.configured ? 'Pronto' : 'Incompleto',
      selected: active,
      defaultOpen: true,
      expandOnActivate: true,
      onActivate: () => onSelect(database.id),
      // Abrir uma conexão que não é a ativa a torna ativa: é ela que traz as tabelas.
      onToggle: (open) => {
        if (open && !active) onSelect(database.id);
      }
    };
    if (!active) return { ...connection, lazy: database.configured, defaultOpen: false };
    if (!schema) return connection;
    const tables = filterTables(schema.tables, term);
    return {
      ...connection,
      children: [
        {
          id: `tables:${database.id}`,
          label: 'Tabelas',
          detail: String(schema.tables.length),
          defaultOpen: true,
          groupLabel: `Tabelas de ${database.id}`,
          children: tables.map((table) => tableNode(table, schema, activeTable, onOpenTable))
        }
      ]
    };
  });
}
