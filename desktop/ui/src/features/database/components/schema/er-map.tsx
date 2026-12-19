import type { DatabaseSchemaResult } from '@/shared/schema';
import { cn, plural } from '@/shared/utils';
import { useMemo, useState } from 'react';

import { ER_BOX_WIDTH, ER_HEADER, ER_ROW, layoutEr } from '../../domain/er-layout';
import styles from './er-map.module.scss';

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
  const toggle = (name: string) => setFocus((current) => (current === name ? null : name));

  return (
    <div className={styles.scroll}>
      <svg
        className={styles.map}
        width={layout.width}
        height={layout.height}
        viewBox={`0 0 ${layout.width} ${layout.height}`}
        // "group", não "img": as caixas são botões focáveis, e um leitor de tela esconde o que está dentro de uma imagem.
        role="group"
        aria-label={`Mapa do esquema: ${plural(layout.boxes.length, 'tabela', 'tabelas')} e ${plural(layout.edges.length, 'relação', 'relações')}`}
      >
        {layout.edges.map((edge) => (
          <path
            key={edge.id}
            d={edge.path}
            className={cn(styles.edge, focus !== null && (touches(edge) ? styles.edgeOn : styles.edgeOff))}
          >
            <title>{edge.id.replace('>', ' → ')}</title>
          </path>
        ))}
        {layout.boxes.map((box) => (
          <g
            key={box.name}
            transform={`translate(${box.x} ${box.y})`}
            className={cn(
              styles.node,
              focus !== null && !related.has(box.name) && focus !== box.name && styles.nodeOff
            )}
          >
            <rect width={ER_BOX_WIDTH} height={box.height} rx={6} className={styles.nodeBox} />
            <g
              role="button"
              tabIndex={0}
              aria-pressed={focus === box.name}
              aria-label={`Realçar as ligações de ${box.name}`}
              className={styles.nodeHeader}
              onClick={() => toggle(box.name)}
              onKeyDown={(event) => {
                if (event.key === 'Enter' || event.key === ' ') {
                  event.preventDefault();
                  toggle(box.name);
                }
              }}
            >
              <rect width={ER_BOX_WIDTH} height={ER_HEADER} rx={6} className={styles.nodeHead} />
              <text x={10} y={ER_HEADER / 2 + 5} className={styles.nodeTitle}>
                {box.name}
              </text>
            </g>
            {box.columns.map((column) => (
              <g key={column.name} transform={`translate(0 ${column.y - box.y - ER_ROW / 2})`}>
                <text x={10} y={ER_ROW / 2 + 4} className={styles.nodeCol}>
                  {column.name}
                </text>
                <text x={ER_BOX_WIDTH - 10} y={ER_ROW / 2 + 4} textAnchor="end" className={styles.nodeType}>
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
