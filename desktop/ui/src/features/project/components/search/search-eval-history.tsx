import { ScrollRegion } from '@/shared/components';
import type { SearchEvalDataset, SearchEvalRunSummary } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';

import { formatUnit, headlineAt, sameDataset, shortHash } from '../../domain/search/search-evals';
import styles from './search.module.scss';

interface RunHistoryProps {
  runs: SearchEvalRunSummary[];
  retention: number;
  dataset: SearchEvalDataset;
  shownId: string | null;
  busy: boolean;
  onOpen: (runId: string) => void;
}

export function RunHistory({ runs, retention, dataset, shownId, busy, onOpen }: RunHistoryProps) {
  return (
    <div className={styles.block}>
      <h4 className={styles.subTitle}>Medições guardadas</h4>
      <ScrollRegion className={styles.tableScroll} label="Medições guardadas">
        <table className={styles.table}>
          <caption>
            Só se comparam medições com a mesma impressão do gabarito. Ficam as {retention} mais recentes do projeto.
          </caption>
          <thead>
            <tr>
              <th scope="col">Quando</th>
              <th scope="col">Gabarito</th>
              <th scope="col">Índice</th>
              <th scope="col" className={styles.numeric}>
                Perguntas
              </th>
              <th scope="col" className={styles.numeric}>
                Recall
              </th>
              <th scope="col" className={styles.numeric}>
                Hit Rate
              </th>
              <th scope="col" className={styles.numeric}>
                MRR
              </th>
              <th scope="col">Abrir</th>
            </tr>
          </thead>
          <tbody>
            {runs.map((run) => {
              const at = headlineAt(run.summary);
              const when = formatEngineDate(run.measuredAt);
              return (
                <tr key={run.id}>
                  <th scope="row" className={styles.nowrap}>
                    {when}
                  </th>
                  <td>
                    <span className={styles.mono}>{shortHash(run.datasetHash)}</span>
                    {sameDataset(run, dataset) ? ' (o de agora)' : ''}
                  </td>
                  <td className={styles.mono}>{run.indexGeneration ?? 'Sem geração'}</td>
                  <td className={styles.numeric}>{run.summary.questions}</td>
                  <td className={styles.numeric}>{at ? `${formatUnit(at.recall)} (@${at.k})` : 'Sem medida'}</td>
                  <td className={styles.numeric}>{at ? `${formatUnit(at.hitRate)} (@${at.k})` : 'Sem medida'}</td>
                  <td className={styles.numeric}>{formatUnit(run.summary.mrr)}</td>
                  <td>
                    {run.id === shownId ? (
                      <span className={styles.muted}>Aberta acima</span>
                    ) : (
                      <Button
                        type="button"
                        variant="text"
                        size="small"
                        disabled={busy}
                        aria-label={`Abrir a medição de ${when}`}
                        onClick={() => onOpen(run.id)}
                      >
                        Abrir
                      </Button>
                    )}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </ScrollRegion>
    </div>
  );
}
