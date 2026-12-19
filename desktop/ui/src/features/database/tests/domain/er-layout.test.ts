import { describe, expect, it } from 'vitest';

import { ER_BOX_WIDTH, ER_HEADER, ER_ROW, layoutEr } from '../../domain/er-layout';

const column = (name: string, primaryKey = false) => ({ name, type: 'int', nullable: false, primaryKey });
const table = (name: string, ...columns: ReturnType<typeof column>[]) => ({
  name,
  columns,
  rowEstimate: null,
  sizeBytes: null
});

const schema = {
  tables: [
    table('clientes', column('id', true)),
    table('pedidos', column('id', true), column('cliente_id')),
    table('itens', column('id', true), column('pedido_id')),
    table('produtos', column('id', true))
  ],
  indexes: [],
  relations: [
    { fromTable: 'pedidos', fromColumn: 'cliente_id', toTable: 'clientes', toColumn: 'id' },
    { fromTable: 'itens', fromColumn: 'pedido_id', toTable: 'pedidos', toColumn: 'id' }
  ]
};

describe('layoutEr', () => {
  it('põe as tabelas em grade, sem uma sobre a outra, e dimensiona a área pelo que cabe', () => {
    const layout = layoutEr(schema);

    expect(layout.boxes.map((box) => box.name)).toEqual(['clientes', 'pedidos', 'itens', 'produtos']);
    expect(new Set(layout.boxes.map((box) => `${box.x},${box.y}`)).size).toBe(4);
    for (const box of layout.boxes) {
      expect(box.x + ER_BOX_WIDTH).toBeLessThanOrEqual(layout.width);
      expect(box.y + box.height).toBeLessThanOrEqual(layout.height);
    }
  });

  it('cada coluna fica na própria linha e a chave estrangeira vem marcada', () => {
    const pedidos = layoutEr(schema).boxes.find((box) => box.name === 'pedidos')!;

    expect(pedidos.columns[1]).toMatchObject({ name: 'cliente_id', foreignKey: true, primaryKey: false });
    expect(pedidos.columns[0]).toMatchObject({ name: 'id', foreignKey: false, primaryKey: true });
    expect(pedidos.columns[1]!.y - pedidos.columns[0]!.y).toBe(ER_ROW);
    expect(pedidos.columns[0]!.y).toBe(pedidos.y + ER_HEADER + ER_ROW / 2);
  });

  it('cria uma ligação por relação, encostada nas colunas das duas pontas', () => {
    const layout = layoutEr(schema);

    expect(layout.edges.map((edge) => edge.id)).toEqual([
      'pedidos.cliente_id>clientes.id',
      'itens.pedido_id>pedidos.id'
    ]);
    const first = layout.edges[0]!;
    const from = layout.boxes.find((box) => box.name === 'pedidos')!;
    const to = layout.boxes.find((box) => box.name === 'clientes')!;
    // pedidos está à direita de clientes: sai pela esquerda de pedidos e chega pela direita de clientes.
    expect(from.x).toBeGreaterThan(to.x);
    expect(first.path.startsWith(`M ${from.x} ${from.columns[1]!.y}`)).toBe(true);
    expect(first.path.endsWith(`${to.x + ER_BOX_WIDTH} ${to.columns[0]!.y}`)).toBe(true);
  });

  it('ignora relação para tabela ou coluna que não existe e aceita esquema vazio', () => {
    const broken = { ...schema, relations: [{ fromTable: 'x', fromColumn: 'a', toTable: 'clientes', toColumn: 'id' }] };

    expect(layoutEr(broken).edges).toEqual([]);
    expect(layoutEr({ tables: [], relations: [], indexes: [] })).toMatchObject({ boxes: [], edges: [] });
  });

  it('tabelas na mesma coluna da grade se ligam pelo lado direito, abrindo a curva para fora', () => {
    const layout = layoutEr(schema);
    const itens = layout.boxes.find((box) => box.name === 'itens')!;
    const clientes = layout.boxes.find((box) => box.name === 'clientes')!;
    expect(itens.x).toBe(clientes.x);

    const same = layoutEr({
      ...schema,
      relations: [{ fromTable: 'itens', fromColumn: 'pedido_id', toTable: 'clientes', toColumn: 'id' }]
    });

    const edge = same.edges[0]!;
    const rightSide = clientes.x + ER_BOX_WIDTH;
    expect(edge.path.startsWith(`M ${rightSide} `)).toBe(true);
    expect(edge.path.endsWith(`${rightSide} ${clientes.columns[0]!.y}`)).toBe(true);
  });
});
