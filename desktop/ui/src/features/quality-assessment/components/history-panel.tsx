import type { EngineClient } from '@/shared/api';
import { EmptyState, ResourceView, SectionCard, StatusChip } from '@/shared/components';
import type { AssessmentHistory } from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';

import {
  assessmentStateLabel,
  executionStateLabel,
  executionTone,
  kindLabel,
  rateLabel,
  verdictLabel,
  verdictTone
} from '../domain/labels';
import { useHistory } from '../hooks/use-assessments';
import styles from './assessment.module.scss';
import { CoverageSection } from './coverage-section';
import { TrendSection } from './trend-section';

interface HistoryPanelProps {
  client: EngineClient;
  projectId: string;
  /** Abre a avaliação na lista ao lado. */
  onOpen: (assessmentId: string) => void;
}

/**
 * O painel do projeto: contagens que saem do que o motor gravou, a tendência da taxa de aprovação (gráfico só com execuções
 * suficientes), a cobertura do mapa com os três sinais de risco por item e o histórico, com o veredito e a taxa da última
 * execução de cada avaliação. Nada aqui é uma nota única: cada número diz de onde vem.
 */
export function HistoryPanel({ client, projectId, onOpen }: HistoryPanelProps) {
  const resource = useHistory(client, projectId);
  return (
    <ResourceView resource={resource} loading="Lendo o histórico…" fallbackError="Não foi possível ler o histórico.">
      {(history) => <HistoryView history={history} onOpen={onOpen} />}
    </ResourceView>
  );
}

function HistoryView({ history, onOpen }: { history: AssessmentHistory; onOpen: (assessmentId: string) => void }) {
  const { counts, items, trend, trendMinimum, passRateFormula, coverage } = history;
  if (items.length === 0) {
    return (
      <EmptyState
        action={
          <Button type="button" variant="contained" onClick={() => onOpen('new')}>
            Nova avaliação
          </Button>
        }
      >
        Nenhuma avaliação neste projeto ainda.
      </EmptyState>
    );
  }
  const scenarios = counts.scenarios;
  return (
    <div className={styles.stack}>
      <SectionCard title="Contagens">
        <div className={styles.counts} role="group" aria-label="Avaliações">
          <StatusChip>{plural(counts.assessments, 'avaliação', 'avaliações')}</StatusChip>
          <StatusChip tone="success">{plural(counts.open, 'aberta', 'abertas')}</StatusChip>
          {counts.cancelled > 0 ? <StatusChip>{plural(counts.cancelled, 'cancelada', 'canceladas')}</StatusChip> : null}
          <StatusChip>{plural(counts.executed, 'executada', 'executadas')}</StatusChip>
        </div>
        <div className={styles.counts} role="group" aria-label="Cenários da última execução de cada avaliação">
          <StatusChip tone="success">{plural(scenarios.passed, 'passou', 'passaram')}</StatusChip>
          <StatusChip tone={scenarios.failed > 0 ? 'danger' : 'neutral'}>
            {plural(scenarios.failed, 'falhou', 'falharam')}
          </StatusChip>
          <StatusChip tone={scenarios.blocked > 0 ? 'warning' : 'neutral'}>
            {plural(scenarios.blocked, 'bloqueado', 'bloqueados')}
          </StatusChip>
          <StatusChip tone={scenarios.inconclusive > 0 ? 'warning' : 'neutral'}>
            {plural(scenarios.inconclusive, 'sem conclusão', 'sem conclusão')}
          </StatusChip>
          <StatusChip>{plural(scenarios.notRun, 'não rodou', 'não rodaram')}</StatusChip>
        </div>
        <p className={styles.muted}>
          Os números vêm da última execução gravada de cada avaliação. Apagar uma avaliação tira os cenários dela da
          conta.
        </p>
      </SectionCard>

      <TrendSection trend={trend} minimum={trendMinimum} formula={passRateFormula} />

      <CoverageSection coverage={coverage} onOpen={onOpen} />

      <SectionCard title="Histórico">
        <div className={styles.tableWrap}>
          <table className={styles.table}>
            <thead>
              <tr>
                <th scope="col">Criada em</th>
                <th scope="col">Ambiente</th>
                <th scope="col">Última execução</th>
                <th scope="col">Cenários</th>
                <th scope="col">Veredito</th>
                <th scope="col">Taxa</th>
                <th scope="col">
                  <span className="visually-hidden">Ações</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {items.map((item) => (
                <tr key={item.id}>
                  <td>{formatEngineDate(item.createdAt)}</td>
                  <td>
                    <span className={styles.mono}>{item.baseUrl}</span>
                    <br />
                    <span className={styles.muted}>
                      {`${kindLabel(item.kind)}${item.state === 'open' ? '' : ` · ${assessmentStateLabel(item.state).toLowerCase()}`}`}
                    </span>
                  </td>
                  <td>
                    {item.executionState ? (
                      <StatusChip tone={executionTone(item.executionState)}>
                        {executionStateLabel(item.executionState)}
                      </StatusChip>
                    ) : (
                      <span className={styles.muted}>Nunca executada</span>
                    )}
                  </td>
                  <td>
                    {item.totals
                      ? `${item.totals.passed} de ${
                          item.totals.passed +
                          item.totals.failed +
                          item.totals.blocked +
                          item.totals.inconclusive +
                          item.totals.notRun
                        } passaram`
                      : ''}
                  </td>
                  <td>
                    {item.verdict ? (
                      <StatusChip tone={verdictTone(item.verdict)}>{verdictLabel(item.verdict)}</StatusChip>
                    ) : null}
                  </td>
                  <td>{item.verdict ? rateLabel(item.passRate) : ''}</td>
                  <td>
                    <Button
                      type="button"
                      variant="text"
                      size="small"
                      aria-label={`Abrir a avaliação de ${formatEngineDate(item.createdAt)}`}
                      onClick={() => onOpen(item.id)}
                    >
                      Abrir
                    </Button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </SectionCard>
    </div>
  );
}
