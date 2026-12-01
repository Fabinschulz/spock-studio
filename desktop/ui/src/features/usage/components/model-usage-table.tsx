import type { ModelUsage } from '@/shared/schema';

import { formatCount } from '../domain/usage-format';
import { modelRows } from '../domain/usage-rows';
import { ShareCell } from './share-cell';
import styles from './usage-table.module.scss';

export function ModelUsageTable({ byModel }: { byModel: readonly ModelUsage[] }) {
  return (
    <table className={styles.table}>
      <caption className="visually-hidden">Uso de modelos por modelo, do que mais gastou ao que menos</caption>
      <thead>
        <tr>
          <th scope="col">Modelo</th>
          <th scope="col">Finalidades</th>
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
        {modelRows(byModel).map((row) => (
          <tr key={row.key}>
            <th scope="row">
              {row.name}
              {row.provider ? <span className={styles.detail}>{row.provider}</span> : null}
            </th>
            <td>{row.purposes}</td>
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
