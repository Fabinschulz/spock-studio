import { ScrollRegion } from '@/shared/components';
import type { DatabaseQueryResult } from '@/shared/schema';

import styles from './result-grid.module.scss';

/** As linhas de um resultado (ou de um plano) numa tabela de cabeçalho fixo; a rolagem é só dela. */
export function ResultGrid({ result, label }: { result: DatabaseQueryResult; label: string }) {
  return (
    <ScrollRegion className={styles.wrap} label={label}>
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
    </ScrollRegion>
  );
}
