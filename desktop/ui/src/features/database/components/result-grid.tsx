import type { DatabaseQueryResult } from '@/shared/schema';

import styles from './result-grid.module.scss';

/** As linhas de um resultado (ou de um plano) numa tabela de cabeçalho fixo; a rolagem é só dela. */
export function ResultGrid({ result, label }: { result: DatabaseQueryResult; label: string }) {
  return (
    // O quadro rola nos dois eixos: entra na ordem do Tab para o teclado conseguir percorrer um resultado largo.
    // eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex -- região rolável, rotulada abaixo.
    <div className={styles.wrap} role="region" aria-label={label} tabIndex={0}>
      <table className={styles.table}>
        <thead>
          <tr>
            {result.columns.map((column) => (
              <th key={column} scope="col">
                {column}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {result.rows.map((row, index) => (
            <tr key={index}>
              {row.map((cell, cellIndex) => (
                <td key={cellIndex}>{cell === null ? <span className={styles.null}>nulo</span> : String(cell)}</td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
