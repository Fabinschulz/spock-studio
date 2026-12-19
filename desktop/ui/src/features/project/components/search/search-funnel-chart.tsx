import type { SearchTraceRound } from '@/shared/schema';

import { CHART_COLOR, funnelStages, funnelSummary } from '../../domain/search/search-charts';
import { barColor } from './search-chart-options';
import styles from './search.module.scss';

/** O funil de uma rodada: quantos candidatos seguem depois de cada etapa. A tabela da rodada vem logo abaixo. */
export function FunnelChart({ round }: { round: SearchTraceRound }) {
  const stages = funnelStages(round);
  if (stages === null) {
    return (
      <p className={styles.note}>
        As contagens desta rodada não fecham entre si no rastro, então o funil não foi desenhado. Elas estão na tabela.
      </p>
    );
  }
  const max = Math.max(1, ...stages.map((stage) => stage.value));
  return (
    <div className={styles.chart} role="img" aria-label={funnelSummary(stages)}>
      <ol className={styles.bars}>
        {stages.map((stage) => (
          <li key={stage.label} className={styles.barRow}>
            <span className={styles.barLabel}>{stage.label}</span>
            <span className={styles.barTrack}>
              <span
                className={styles.bar}
                data-empty={stage.value === 0}
                style={{ ...barColor(CHART_COLOR[stage.tone]), inlineSize: `${(stage.value / max) * 100}%` }}
              />
            </span>
            <span className={styles.barValue}>{stage.value}</span>
            <span className={styles.barChange}>{stage.change ?? ''}</span>
          </li>
        ))}
      </ol>
    </div>
  );
}
