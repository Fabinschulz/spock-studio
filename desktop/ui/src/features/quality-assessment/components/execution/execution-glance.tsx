import { Disclosure, MetricGrid, MetricItem } from '@/shared/components';
import type { AssessmentExecution } from '@/shared/schema';
import { plural } from '@/shared/utils';

import { executionGlanceSummary, failureClassHintLine, stepsReading } from '../../domain/assessment-execution-readings';
import { executionMetrics, formatDuration } from '../../domain/metrics';
import { executionStateLabel, executionTone } from '../../domain/labels';
import styles from '../common/common.module.scss';

/** Numeros reais da ultima corrida desta avaliacao: totais, tempos e falhas, sem inventar saude. */
export function ExecutionGlance({ execution }: { execution: AssessmentExecution }) {
  const { totals } = execution;
  const metrics = executionMetrics(execution);
  const failureHint = failureClassHintLine(execution);

  return (
    <div className={styles.glance}>
      <p className={styles.glanceSummary} role="status">
        {executionGlanceSummary(execution)}
      </p>
      <MetricGrid aria-label="Resumo da execução" density="compact">
        <MetricItem label="Estado" value={executionStateLabel(execution.state)} tone={executionTone(execution.state)} />
        <MetricItem label="Passaram" value={totals.passed} tone={totals.passed > 0 ? 'success' : 'neutral'} />
        <MetricItem label="Falharam" value={totals.failed} tone={totals.failed > 0 ? 'danger' : 'neutral'} />
        <MetricItem label="Bloqueados" value={totals.blocked} tone={totals.blocked > 0 ? 'warning' : 'neutral'} />
        <MetricItem
          label="Passos"
          value={metrics.steps}
          hint={metrics.steps > 0 ? formatDuration(metrics.stepsMs) : 'Nenhum ainda'}
        />
        {totals.notRun > 0 ? (
          <MetricItem label="Não rodaram" value={totals.notRun} hint={plural(totals.notRun, 'cenario', 'cenarios')} />
        ) : null}
      </MetricGrid>
      <Disclosure summary="Como ler este resumo">
        <dl className={styles.readingList}>
          <div>
            <dt>Passaram / Falharam / Bloqueados</dt>
            <dd>
              Contagens desta corrida, como o motor decidiu por regra. Bloqueados e nao rodados nao formam uma
              &quot;nota&quot; da avaliacao; a taxa agregada do projeto fica no Painel.
            </dd>
          </div>
          <div>
            <dt>Passos e tempo</dt>
            <dd>{stepsReading(execution)} Tempos completos tambem aparecem na secao Metricas abaixo.</dd>
          </div>
          {failureHint ? (
            <div>
              <dt>Tipos de problema</dt>
              <dd>{failureHint}. Sao classes do motor, nao um score de qualidade.</dd>
            </div>
          ) : null}
          {execution.limitations.length > 0 ? (
            <div>
              <dt>Limitações</dt>
              <dd>{execution.limitations.join(' ')}</dd>
            </div>
          ) : null}
        </dl>
      </Disclosure>
    </div>
  );
}
