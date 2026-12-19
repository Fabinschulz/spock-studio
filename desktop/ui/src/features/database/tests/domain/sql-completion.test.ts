import { describe, expect, it } from 'vitest';

import type { DatabaseSchemaResult } from '@/shared/schema';

import { dialectNameOf, sqlSchemaOf } from '../../domain/sql-completion';

const column = (name: string) => ({ name, type: 'text', nullable: false, primaryKey: false });

const schema: DatabaseSchemaResult = {
  tables: [
    { name: 'clientes', columns: [column('id'), column('nome')], rowEstimate: null, sizeBytes: null },
    { name: 'public.pedidos', columns: [column('id'), column('cliente_id')], rowEstimate: null, sizeBytes: null }
  ],
  indexes: [],
  relations: []
};

describe('sqlSchemaOf', () => {
  it('mapeia cada tabela às suas colunas, mantendo o esquema no nome', () => {
    expect(sqlSchemaOf(schema)).toEqual({
      clientes: ['id', 'nome'],
      'public.pedidos': ['id', 'cliente_id']
    });
  });

  it('sem esquema não oferece nada', () => {
    expect(sqlSchemaOf(null)).toEqual({});
  });
});

describe('dialectNameOf', () => {
  it.each([
    ['postgres', 'postgresql'],
    ['mysql', 'mysql'],
    ['mariadb', 'mariadb'],
    ['sqlserver', 'mssql'],
    ['sqlite', 'sqlite']
  ])('%s usa o dialeto %s', (engine, dialect) => {
    expect(dialectNameOf(engine)).toBe(dialect);
  });

  it('um motor desconhecido cai no SQL padrão', () => {
    expect(dialectNameOf('oracle')).toBeNull();
  });
});
