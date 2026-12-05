import type { DatabaseSchemaResult } from '@/shared/schema';

/** As tabelas e colunas que o editor oferece ao autocompletar: só as que o banco declarou, nada inventado. */
export function sqlSchemaOf(schema: DatabaseSchemaResult | null): Record<string, string[]> {
  const tables: Record<string, string[]> = {};
  for (const table of schema?.tables ?? []) {
    tables[table.name] = table.columns.map((column) => column.name);
  }
  return tables;
}

/** O dialeto de cada motor que o Spock conecta; `null` cai no SQL padrão. */
export type SqlDialectName = 'postgresql' | 'mysql' | 'mariadb' | 'mssql' | 'sqlite';

export function dialectNameOf(engine: string): SqlDialectName | null {
  switch (engine) {
    case 'postgres':
      return 'postgresql';
    case 'mysql':
      return 'mysql';
    case 'mariadb':
      return 'mariadb';
    case 'sqlserver':
      return 'mssql';
    case 'sqlite':
      return 'sqlite';
    default:
      return null;
  }
}
