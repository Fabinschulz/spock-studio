import type { EngineClient } from '@/shared/api';
import {
  Disclosure,
  EmptyState,
  MetricGrid,
  MetricItem,
  PageSection,
  ResourceView,
  StatusChip
} from '@/shared/components';
import type { AssessmentHistory } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';

import {
  aggregatePassRate,
  coverageReading,
  historyGlanceSummary,
  passRateReading,
  scenariosReading,
  trendReading
} from '../../domain/history-readings';
import {
  assessmentStateLabel,
  executionStateLabel,
  executionTone,
  kindLabel,
  rateLabel,
  verdictLabel,
  verdictTone
} from '../../domain/labels';
import { useHistory } from '../../hooks/use-assessments';
import styles from '../common/common.module.scss';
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
  const passRate = aggregatePassRate(scenarios);
  const coverageRate = coverage?.summary.rate ?? null;
  const pass = passRateReading(history);
  const scenarioRead = scenariosReading(history);
  const cover = coverageReading(history);
  const trendRead = trendReading(history);
  return (
    <div className={styles.stack}>
      <div className={styles.glance}>
        <MetricGrid aria-label="Resumo do painel" density="compact">
          <MetricItem label="Avaliações" value={counts.assessments} />
          <MetricItem label="Abertas" value={counts.open} tone={counts.open > 0 ? 'success' : 'neutral'} />
          <MetricItem
            label="Cenários que falharam"
            value={scenarios.failed}
            tone={scenarios.failed > 0 ? 'danger' : 'neutral'}
          />
          <MetricItem
            label="Cobertura do mapa"
            value={coverage ? rateLabel(coverageRate) : 'Sem mapa'}
            hint={
              coverage
                ? `${coverage.summary.covered} de ${coverage.summary.total} itens`
                : 'Ainda sem mapa de referência'
            }
          />
          <MetricItem label="Taxa de aprovação" value={rateLabel(passRate)} hint={passRateFormula || pass.meaning} />
        </MetricGrid>
        <p className={styles.glanceSummary} role="status">
          {historyGlanceSummary(history)}
        </p>
        <Disclosure summary="Como ler os números deste painel">
          <dl className={styles.readingList} aria-label="Como ler os números deste painel">
            <div>
              <dt>Taxa de aprovação (projeto)</dt>
              <dd>
                {pass.reading} {pass.limits}
              </dd>
            </div>
            <div>
              <dt>Cenários</dt>
              <dd>
                {scenarioRead.reading} {scenarioRead.limits}
              </dd>
            </div>
            <div>
              <dt>Cobertura do mapa</dt>
              <dd>
                {cover.reading} {cover.limits}
              </dd>
            </div>
            <div>
              <dt>Tendência</dt>
              <dd>
                {trendRead.reading} {trendRead.limits}
              </dd>
            </div>
          </dl>
          <p className={styles.muted}>
            Contagens e taxa saem da última execução gravada de cada avaliação. A cobertura vem do mapa de rotas da
            avaliação de referência. A tendência só vira gráfico com {trendMinimum} execuções terminadas. Nada aqui é
            uma nota única do produto.
          </p>
        </Disclosure>
      </div>

      <PageSection title="Contagens">
        <MetricGrid aria-label="Avaliações" density="compact">
          <MetricItem label="Avaliações" value={counts.assessments} />
          <MetricItem label="Abertas" value={counts.open} tone="success" />
          {counts.cancelled > 0 ? <MetricItem label="Canceladas" value={counts.cancelled} /> : null}
          <MetricItem label="Executadas" value={counts.executed} />
        </MetricGrid>
        <MetricGrid aria-label="Cenários da última execução de cada avaliação" density="compact">
          <MetricItem label="Passaram" value={scenarios.passed} tone="success" />
          <MetricItem label="Falharam" value={scenarios.failed} tone={scenarios.failed > 0 ? 'danger' : 'neutral'} />
          <MetricItem
            label="Bloqueados"
            value={scenarios.blocked}
            tone={scenarios.blocked > 0 ? 'warning' : 'neutral'}
          />
          <MetricItem
            label="Sem conclusão"
            value={scenarios.inconclusive}
            tone={scenarios.inconclusive > 0 ? 'warning' : 'neutral'}
          />
          <MetricItem label="Não rodaram" value={scenarios.notRun} />
        </MetricGrid>
        <Disclosure summary="Como estas contagens são calculadas">
          <p className={styles.muted}>
            Números da última execução gravada de cada avaliação. Apagar uma avaliação tira os cenários dela da conta.
          </p>
        </Disclosure>
      </PageSection>

      <TrendSection trend={trend} minimum={trendMinimum} formula={passRateFormula} />
      <CoverageSection coverage={coverage} onOpen={onOpen} />

      <PageSection title="Histórico">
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
      </PageSection>
    </div>
  );
}
