import type { DatabaseSchemaResult } from '@/shared/schema';
import { cn } from '@/shared/utils';
import { useMemo, useState } from 'react';

import { ER_BOX_WIDTH, ER_HEADER, ER_ROW, layoutEr } from '../domain/er-layout';
import styles from './database-studio.module.scss';

/**
 * O esquema desenhado: uma caixa por tabela e uma curva por chave estrangeira, da coluna que aponta à que recebe.
 * Escolher uma tabela realça as ligações dela e apaga o resto.
 */
export function ErMap({ schema }: { schema: DatabaseSchemaResult }) {
  const layout = useMemo(() => layoutEr(schema), [schema]);
  const [focus, setFocus] = useState<string | null>(null);

  const touches = (edge: { fromTable: string; toTable: string }) =>
    focus === null || edge.fromTable === focus || edge.toTable === focus;
  const related = new Set(
    focus === null ? [] : layout.edges.filter(touches).flatMap((edge) => [edge.fromTable, edge.toTable])
  );

  return (
    <div className={styles.erMapScroll}>
      <svg
        className={styles.erMap}
        width={layout.width}
        height={layout.height}
        viewBox={`0 0 ${layout.width} ${layout.height}`}
        role="img"
        aria-label={`Mapa do esquema: ${layout.boxes.length} tabelas e ${layout.edges.length} relações`}
      >
        {layout.edges.map((edge) => (
          <path
            key={edge.id}
            d={edge.path}
            className={cn(styles.erEdge, focus !== null && (touches(edge) ? styles.erEdgeOn : styles.erEdgeOff))}
          >
            <title>{edge.id.replace('>', ' → ')}</title>
          </path>
        ))}
        {layout.boxes.map((box) => (
          <g
            key={box.name}
            transform={`translate(${box.x} ${box.y})`}
            className={cn(
              styles.erNode,
              focus !== null && !related.has(box.name) && focus !== box.name && styles.erNodeOff
            )}
          >
            <rect width={ER_BOX_WIDTH} height={box.height} rx={6} className={styles.erNodeBox} />
            <g
              role="button"
              tabIndex={0}
              aria-pressed={focus === box.name}
              aria-label={`Realçar as ligações de ${box.name}`}
              className={styles.erNodeHeader}
              onClick={() => setFocus((current) => (current === box.name ? null : box.name))}
              onKeyDown={(event) => {
                if (event.key === 'Enter' || event.key === ' ') {
                  event.preventDefault();
                  setFocus((current) => (current === box.name ? null : box.name));
                }
              }}
            >
              <rect width={ER_BOX_WIDTH} height={ER_HEADER} rx={6} className={styles.erNodeHead} />
              <text x={10} y={ER_HEADER / 2 + 5} className={styles.erNodeTitle}>
                {box.name}
              </text>
            </g>
            {box.columns.map((column) => (
              <g key={column.name} transform={`translate(0 ${column.y - box.y - ER_ROW / 2})`}>
                <text x={10} y={ER_ROW / 2 + 4} className={styles.erNodeCol}>
                  {column.name}
                </text>
                <text x={ER_BOX_WIDTH - 10} y={ER_ROW / 2 + 4} textAnchor="end" className={styles.erNodeType}>
                  {column.primaryKey ? 'PK ' : ''}
                  {column.foreignKey ? 'FK ' : ''}
                  {column.type}
                </text>
              </g>
            ))}
          </g>
        ))}
      </svg>
    </div>
  );
}
