import type { DatabaseSchemaResult } from '@/shared/schema';

export const ER_BOX_WIDTH = 220;
export const ER_HEADER = 28;
export const ER_ROW = 20;
const GAP_X = 96;
const GAP_Y = 40;
const MARGIN = 16;

export interface ErColumn {
  name: string;
  type: string;
  primaryKey: boolean;
  foreignKey: boolean;
  /** O centro da linha da coluna, onde as ligações encostam. */
  y: number;
}

export interface ErBox {
  name: string;
  x: number;
  y: number;
  height: number;
  columns: ErColumn[];
}

export interface ErEdge {
  id: string;
  fromTable: string;
  toTable: string;
  /** Curva da coluna de origem à de destino. */
  path: string;
}

export interface ErLayout {
  width: number;
  height: number;
  boxes: ErBox[];
  edges: ErEdge[];
}

/** As tabelas em grade, na ordem do esquema, e uma curva por chave estrangeira entre as colunas dela. */
export function layoutEr(schema: DatabaseSchemaResult): ErLayout {
  const tables = schema.tables;
  const perRow = Math.max(1, Math.ceil(Math.sqrt(tables.length)));
  const foreign = new Set(schema.relations.map((relation) => `${relation.fromTable}.${relation.fromColumn}`));
  const heightOf = (columns: number) => ER_HEADER + columns * ER_ROW;

  const rowHeights: number[] = [];
  tables.forEach((table, index) => {
    const row = Math.floor(index / perRow);
    rowHeights[row] = Math.max(rowHeights[row] ?? 0, heightOf(table.columns.length));
  });
  const rowTops = rowHeights.map((_, row) => MARGIN + rowHeights.slice(0, row).reduce((sum, h) => sum + h + GAP_Y, 0));

  const boxes: ErBox[] = tables.map((table, index) => {
    const x = MARGIN + (index % perRow) * (ER_BOX_WIDTH + GAP_X);
    const y = rowTops[Math.floor(index / perRow)] ?? MARGIN;
    return {
      name: table.name,
      x,
      y,
      height: heightOf(table.columns.length),
      columns: table.columns.map((col, position) => ({
        name: col.name,
        type: col.type,
        primaryKey: col.primaryKey,
        foreignKey: foreign.has(`${table.name}.${col.name}`),
        y: y + ER_HEADER + position * ER_ROW + ER_ROW / 2
      }))
    };
  });

  const byName = new Map(boxes.map((box) => [box.name, box]));
  const edges: ErEdge[] = [];
  for (const relation of schema.relations) {
    const from = byName.get(relation.fromTable);
    const to = byName.get(relation.toTable);
    const fromY = from?.columns.find((col) => col.name === relation.fromColumn)?.y;
    const toY = to?.columns.find((col) => col.name === relation.toColumn)?.y;
    if (!from || !to || fromY === undefined || toY === undefined) continue;
    edges.push({
      id: `${relation.fromTable}.${relation.fromColumn}>${relation.toTable}.${relation.toColumn}`,
      fromTable: relation.fromTable,
      toTable: relation.toTable,
      path: curve(from, fromY, to, toY)
    });
  }

  const width = boxes.reduce((max, box) => Math.max(max, box.x + ER_BOX_WIDTH), 0) + MARGIN;
  const height = boxes.reduce((max, box) => Math.max(max, box.y + box.height), 0) + MARGIN;
  return { width, height, boxes, edges };
}

function curve(from: ErBox, fromY: number, to: ErBox, toY: number): string {
  // Mesma coluna da grade (inclusive a tabela que aponta para si): as pontas ficam do lado direito e a curva abre para fora.
  if (from.x === to.x) {
    const x = from.x + ER_BOX_WIDTH;
    const bulge = GAP_X * 0.6;
    return `M ${x} ${fromY} C ${x + bulge} ${fromY}, ${x + bulge} ${toY}, ${x} ${toY}`;
  }
  const leftToRight = from.x < to.x;
  const startX = leftToRight ? from.x + ER_BOX_WIDTH : from.x;
  const endX = leftToRight ? to.x : to.x + ER_BOX_WIDTH;
  const handle = (leftToRight ? 1 : -1) * (Math.abs(endX - startX) / 2);
  return `M ${startX} ${fromY} C ${startX + handle} ${fromY}, ${endX - handle} ${toY}, ${endX} ${toY}`;
}
