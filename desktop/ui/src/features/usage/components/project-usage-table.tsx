import type { ProjectUsage } from '@/shared/schema';

import { formatCount } from '../domain/usage-format';
import { projectRows } from '../domain/usage-rows';
import { ShareCell } from './share-cell';
import styles from './usage-table.module.scss';

export function ProjectUsageTable({ byProject }: { byProject: readonly ProjectUsage[] }) {
  return (
    <table className={styles.table}>
      <caption className="visually-hidden">Uso de modelos por projeto, do que mais gastou ao que menos</caption>
      <thead>
        <tr>
          <th scope="col">Projeto</th>
          <th scope="col" className={styles.number}>
            Execuções
          </th>
          <th scope="col" className={styles.number}>
            Chamadas
          </th>
          <th scope="col" className={styles.number}>
            Tokens de entrada
          </th>
          <th scope="col" className={styles.number}>
            Tokens de saída
          </th>
          <th scope="col">Parte dos tokens</th>
        </tr>
      </thead>
      <tbody>
        {projectRows(byProject).map((row) => (
          <tr key={row.key}>
            <th scope="row">
              {row.name}
              <span className={styles.detail}>{row.models}</span>
            </th>
            <td className={styles.number}>{formatCount(row.runs)}</td>
            <td className={styles.number}>{formatCount(row.calls)}</td>
            <td className={styles.number}>{formatCount(row.inputTokens)}</td>
            <td className={styles.number}>{formatCount(row.outputTokens)}</td>
            <ShareCell percent={row.percent} label={row.shareLabel} />
          </tr>
        ))}
      </tbody>
    </table>
  );
}
