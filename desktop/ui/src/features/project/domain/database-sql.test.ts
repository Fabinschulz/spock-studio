import { describe, expect, it } from 'vitest';

import { filterTables, foreignKeysOf, neighborsOf, previewSql, rememberQuery, resultToCsv } from './database-sql';

const schema = {
  tables: [
    { name: 'clientes', columns: [{ name: 'id', type: 'int', nullable: false, primaryKey: true }] },
    { name: 'pedidos', columns: [{ name: 'cliente_id', type: 'int', nullable: false, primaryKey: false }] },
    { name: 'itens', columns: [{ name: 'pedido_id', type: 'int', nullable: false, primaryKey: false }] }
  ],
  relations: [
    { fromTable: 'pedidos', fromColumn: 'cliente_id', toTable: 'clientes', toColumn: 'id' },
    { fromTable: 'itens', fromColumn: 'pedido_id', toTable: 'pedidos', toColumn: 'id' }
  ]
};

describe('previewSql', () => {
  it.each([
    ['postgres', 'SELECT * FROM "clientes" LIMIT 100'],
    ['sqlite', 'SELECT * FROM "clientes" LIMIT 100'],
    ['mysql', 'SELECT * FROM `clientes` LIMIT 100'],
    ['mariadb', 'SELECT * FROM `clientes` LIMIT 100'],
    ['sqlserver', 'SELECT TOP 100 * FROM [clientes]']
  ])('em %s usa a aspa e o limite do motor', (engine, expected) => {
    expect(previewSql(engine, 'clientes')).toBe(expected);
  });

  it('protege cada parte de esquema.tabela e a aspa que vier no nome', () => {
    expect(previewSql('postgres', 'vendas.pedidos')).toBe('SELECT * FROM "vendas"."pedidos" LIMIT 100');
    expect(previewSql('postgres', 'a"b')).toBe('SELECT * FROM "a""b" LIMIT 100');
    expect(previewSql('sqlserver', 'a]b')).toBe('SELECT TOP 100 * FROM [a]]b]');
    expect(previewSql('mysql', 'a`b')).toBe('SELECT * FROM `a``b` LIMIT 100');
  });
});

describe('resultToCsv', () => {
  it('vira CSV com aspas onde há vírgula, aspa ou quebra de linha, e nulo vazio', () => {
    const csv = resultToCsv({
      columns: ['id', 'nome'],
      rows: [
        [1, 'Ana, a "Dev"'],
        [2, null],
        [3, 'duas\nlinhas']
      ],
      rowCount: 3,
      truncated: false
    });

    expect(csv).toBe('id,nome\r\n1,"Ana, a ""Dev"""\r\n2,\r\n3,"duas\nlinhas"');
  });
});

describe('relações do esquema', () => {
  it('diz para onde cada chave estrangeira aponta', () => {
    const keys = foreignKeysOf(schema);

    expect(keys.get('pedidos.cliente_id')).toBe('clientes.id');
    expect(keys.has('clientes.id')).toBe(false);
    expect(foreignKeysOf(null).size).toBe(0);
  });

  it('as vizinhas contam os dois sentidos', () => {
    expect([...neighborsOf(schema, 'pedidos')].sort()).toEqual(['clientes', 'itens']);
    expect([...neighborsOf(schema, 'clientes')]).toEqual(['pedidos']);
    expect(neighborsOf(null, 'x').size).toBe(0);
  });
});

describe('filterTables', () => {
  it('filtra pelo trecho do nome, sem ligar para maiúsculas', () => {
    expect(filterTables(schema.tables, 'PED').map((table) => table.name)).toEqual(['pedidos']);
    expect(filterTables(schema.tables, '  ')).toHaveLength(3);
  });
});

describe('rememberQuery', () => {
  it('põe a mais nova no topo, não duplica e guarda só as últimas', () => {
    expect(rememberQuery(['SELECT 2', 'SELECT 1'], 'SELECT 1')).toEqual(['SELECT 1', 'SELECT 2']);
    expect(rememberQuery(['SELECT 1'], '   ')).toEqual(['SELECT 1']);

    let history: string[] = [];
    for (let n = 0; n < 20; n += 1) history = rememberQuery(history, `SELECT ${n}`);
    expect(history).toHaveLength(15);
    expect(history[0]).toBe('SELECT 19');
  });
});
