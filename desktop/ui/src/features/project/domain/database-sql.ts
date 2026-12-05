import type { DatabaseQueryResult, DatabaseSchemaResult } from '@/shared/schema';

type SchemaTable = DatabaseSchemaResult['tables'][number];

const PREVIEW_ROWS = 100;
const HISTORY_SIZE = 15;

/** Cada motor protege o nome com a sua aspa; um nome com ponto é `esquema.tabela` e cada parte é protegida. */
function quoteIdentifier(engine: string, name: string): string {
  const quote = (part: string) => {
    if (engine === 'mysql' || engine === 'mariadb') return `\`${part.replaceAll('`', '``')}\``;
    if (engine === 'sqlserver') return `[${part.replaceAll(']', ']]')}]`;
    return `"${part.replaceAll('"', '""')}"`;
  };
  return name.split('.').map(quote).join('.');
}

/** As primeiras linhas da tabela: o que um DBA abre antes de qualquer outra coisa. */
export function previewSql(engine: string, table: string): string {
  const from = quoteIdentifier(engine, table);
  return engine === 'sqlserver'
    ? `SELECT TOP ${PREVIEW_ROWS} * FROM ${from}`
    : `SELECT * FROM ${from} LIMIT ${PREVIEW_ROWS}`;
}

function csvCell(value: string | number | boolean | null): string {
  if (value === null) return '';
  const text = String(value);
  return /[",\r\n]/.test(text) ? `"${text.replaceAll('"', '""')}"` : text;
}

/** O resultado como CSV (RFC 4180), para colar numa planilha. Nulo vira célula vazia. */
export function resultToCsv(result: DatabaseQueryResult): string {
  return [result.columns, ...result.rows].map((row) => row.map(csvCell).join(',')).join('\r\n');
}

/** Para cada coluna que referencia outra tabela, "tabela.coluna" de destino: a chave é "tabela.coluna" de origem. */
export function foreignKeysOf(schema: DatabaseSchemaResult | null): ReadonlyMap<string, string> {
  const keys = new Map<string, string>();
  for (const relation of schema?.relations ?? []) {
    keys.set(`${relation.fromTable}.${relation.fromColumn}`, `${relation.toTable}.${relation.toColumn}`);
  }
  return keys;
}

/** Tabelas ligadas à escolhida, de um lado ou do outro: o que muda de uma muda para a vizinha. */
export function neighborsOf(schema: DatabaseSchemaResult | null, table: string): ReadonlySet<string> {
  const neighbors = new Set<string>();
  for (const relation of schema?.relations ?? []) {
    if (relation.fromTable === table) neighbors.add(relation.toTable);
    if (relation.toTable === table) neighbors.add(relation.fromTable);
  }
  return neighbors;
}

/** Os índices da tabela, com a chave primária primeiro. */
export function indexesOf(schema: DatabaseSchemaResult | null, table: string): DatabaseSchemaResult['indexes'] {
  return (schema?.indexes ?? [])
    .filter((index) => index.table === table)
    .sort((a, b) => Number(b.primary) - Number(a.primary) || a.name.localeCompare(b.name));
}

export function filterTables(tables: readonly SchemaTable[], term: string): SchemaTable[] {
  const needle = term.trim().toLocaleLowerCase('pt-BR');
  return needle ? tables.filter((table) => table.name.toLocaleLowerCase('pt-BR').includes(needle)) : [...tables];
}

/** A consulta mais recente vai ao topo; repetir uma consulta a traz de volta em vez de duplicá-la. */
export function rememberQuery(history: readonly string[], sql: string): string[] {
  const text = sql.trim();
  if (!text) return [...history];
  return [text, ...history.filter((entry) => entry !== text)].slice(0, HISTORY_SIZE);
}
