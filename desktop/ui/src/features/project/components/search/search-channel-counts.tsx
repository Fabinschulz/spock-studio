import type { SearchTraceResult } from '@/shared/schema';

import { channelCounts } from '../../domain/search/search-charts';
import { CHANNEL_COLOR } from '../../domain/search/search-chart-axes';
import { barColor } from './search-chart-options';
import styles from './search.module.scss';

/** De qual canal veio cada resultado. A tabela é o gráfico: a barra só repete, em desenho, o número da linha. */
export function ChannelCounts({ results }: { results: readonly SearchTraceResult[] }) {
  const counts = channelCounts(results);
  const max = Math.max(1, ...counts.map((item) => item.count));
  return (
    <div className={styles.tableScroll}>
      <table className={styles.table}>
        <caption>
          De onde vieram os resultados desta busca. "Lexical e símbolos" é o trecho que os dois canais acharam.
        </caption>
        <thead>
          <tr>
            <th scope="col">Canal</th>
            <th scope="col" className={styles.numeric}>
              Resultados
            </th>
            <td aria-hidden="true" />
          </tr>
        </thead>
        <tbody>
          {counts.map((item) => (
            <tr key={item.key}>
              <th scope="row">{item.label}</th>
              <td className={styles.numeric}>{item.count}</td>
              <td className={styles.barCell} aria-hidden="true">
                <span className={styles.barTrack}>
                  <span
                    className={styles.bar}
                    data-empty={item.count === 0}
                    style={{ ...barColor(CHANNEL_COLOR[item.key]), inlineSize: `${(item.count / max) * 100}%` }}
                  />
                </span>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
