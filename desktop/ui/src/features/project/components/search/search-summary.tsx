import { CollapsibleSection, MetricGrid, MetricItem, ScrollRegion, StatusChip } from '@/shared/components';
import type { SearchSummary } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';

import {
  formatDay,
  formatMs,
  fraction,
  noResultHint,
  originLabel,
  OUTCOME_ORDER,
  outcomeInfo
} from '../../domain/search-executions';
import { DailyCharts } from './search-charts';
import styles from './search.module.scss';

/**
 * Os números do que está guardado. Cada cartão diz o denominador e o escopo: são as buscas guardadas neste computador, não
 * toda a história do projeto, e os tempos são só das buscas que consultaram um índice.
 */
export function SearchSummaryView({ summary }: { summary: SearchSummary }) {
  const duration = summary.durationMs;
  const known = new Set<string>(OUTCOME_ORDER);
  const outcomes = [...OUTCOME_ORDER, ...Object.keys(summary.outcomes).filter((outcome) => !known.has(outcome))];

  return (
    <>
      <div className={styles.block}>
        <h3 className={styles.blockTitle}>Resumo</h3>
        <MetricGrid aria-label="Resumo das buscas guardadas" density="compact">
          <MetricItem
            label="Buscas guardadas"
            value={summary.executions.toLocaleString('pt-BR')}
            hint={`Ficam as ${summary.retention} mais recentes por projeto.${summary.since ? ` A mais antiga é de ${formatEngineDate(summary.since)}.` : ''}`}
          />
          <MetricItem
            label="Sem resultado"
            value={fraction(summary.noResult.executions, summary.noResult.searched)}
            hint={noResultHint(summary)}
          />
          <MetricItem
            label="Tempo de execução (mediana)"
            value={duration ? formatMs(duration.median) : 'Sem amostra'}
            hint={
              duration
                ? `Percentil 95: ${formatMs(duration.p95)}. Medido em ${duration.samples} das buscas guardadas, as que consultaram um índice.`
                : 'Nenhuma busca guardada consultou um índice.'
            }
          />
          <MetricItem
            label="Trechos entregues"
            value={`${summary.chunks.delivered} de ${summary.chunks.retrieved}`}
            hint={`Dos trechos que o índice devolveu, ${summary.chunks.withheld} ficaram retidos na conferência contra as regras de agora.`}
          />
        </MetricGrid>
      </div>

      <CollapsibleSection title="Desfechos, origens e dias" hint="Como as buscas terminaram">
        <div className={styles.pair}>
          <div className={styles.block}>
            <h3 className={styles.blockTitle}>Por desfecho</h3>
            <div className={styles.tableScroll}>
              <table className={styles.table}>
                <caption>Cada busca guardada tem um desfecho só.</caption>
                <thead>
                  <tr>
                    <th scope="col">Desfecho</th>
                    <th scope="col">O que quer dizer</th>
                    <th scope="col" className={styles.numeric}>
                      Buscas
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {outcomes.map((outcome) => {
                    const info = outcomeInfo(outcome);
                    return (
                      <tr key={outcome}>
                        <th scope="row">
                          <StatusChip tone={info.tone}>{info.label}</StatusChip>
                        </th>
                        <td>{info.meaning}</td>
                        <td className={styles.numeric}>{summary.outcomes[outcome] ?? 0}</td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          </div>

          <div className={styles.block}>
            <h3 className={styles.blockTitle}>Por origem</h3>
            <div className={styles.tableScroll}>
              <table className={styles.table}>
                <caption>Quem pediu a busca ao motor.</caption>
                <thead>
                  <tr>
                    <th scope="col">Origem</th>
                    <th scope="col" className={styles.numeric}>
                      Buscas
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {summary.origins.map((item) => (
                    <tr key={item.origin}>
                      <th scope="row">{originLabel(item.origin)}</th>
                      <td className={styles.numeric}>{item.executions}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        </div>

        <div className={styles.block}>
          <h3 className={styles.blockTitle}>Por dia</h3>
          <DailyCharts days={summary.days} />
          <ScrollRegion className={styles.tableScroll} label="Buscas por dia">
            <table className={styles.table}>
              <caption>
                O dia é o do seu fuso. Mediana e percentil 95 são só das buscas que consultaram um índice; sem amostra,
                o tempo fica em branco.
              </caption>
              <thead>
                <tr>
                  <th scope="col">Dia</th>
                  <th scope="col" className={styles.numeric}>
                    Buscas
                  </th>
                  <th scope="col" className={styles.numeric}>
                    Sem resultado
                  </th>
                  <th scope="col" className={styles.numeric}>
                    Falhas
                  </th>
                  <th scope="col" className={styles.numeric}>
                    Mediana
                  </th>
                  <th scope="col" className={styles.numeric}>
                    Percentil 95
                  </th>
                  <th scope="col" className={styles.numeric}>
                    Amostras
                  </th>
                </tr>
              </thead>
              <tbody>
                {summary.days.map((day) => (
                  <tr key={day.day}>
                    <th scope="row" className={styles.nowrap}>
                      {formatDay(day.day)}
                    </th>
                    <td className={styles.numeric}>{day.executions}</td>
                    <td className={styles.numeric}>{day.noResult}</td>
                    <td className={styles.numeric}>{day.failed}</td>
                    <td className={styles.numeric}>
                      {day.durationMs ? formatMs(day.durationMs.median) : 'Sem amostra'}
                    </td>
                    <td className={styles.numeric}>{day.durationMs ? formatMs(day.durationMs.p95) : 'Sem amostra'}</td>
                    <td className={styles.numeric}>{day.durationMs?.samples ?? 0}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </ScrollRegion>
        </div>
      </CollapsibleSection>
    </>
  );
}
