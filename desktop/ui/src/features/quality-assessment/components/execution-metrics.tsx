import { SectionCard, StatusChip } from '@/shared/components';
import type { AssessmentExecution } from '@/shared/schema';
import { plural } from '@/shared/utils';

import { executionMetrics, formatDuration } from '../domain/metrics';
import { scenarioStateLabel, scenarioTone } from '../domain/labels';
import { STEP_KIND_LABELS } from '../domain/plan-draft';
import styles from './assessment.module.scss';

/** Os tempos que o motor mediu em cada passo, somados por cenário. Sem passo que rodou, não há o que medir. */
export function ExecutionMetrics({ execution }: { execution: AssessmentExecution }) {
  const metrics = executionMetrics(execution);
  if (metrics.steps === 0) return null;
  return (
    <SectionCard title="Métricas">
      <div className={styles.counts}>
        <StatusChip>{plural(metrics.steps, 'passo', 'passos')}</StatusChip>
        <StatusChip>{`${formatDuration(metrics.stepsMs)} nos passos`}</StatusChip>
        <StatusChip>{`${formatDuration(metrics.averageStepMs)} por passo, em média`}</StatusChip>
        {metrics.stepsWithProblem > 0 ? (
          <StatusChip tone="warning">
            {plural(metrics.stepsWithProblem, 'passo com problema', 'passos com problema')}
          </StatusChip>
        ) : null}
      </div>
      {metrics.slowest ? (
        <p className={styles.muted}>
          {`Passo mais lento: ${STEP_KIND_LABELS[metrics.slowest.kind] ?? metrics.slowest.kind}, passo ${metrics.slowest.position} de ${metrics.slowest.scenarioTitle}, ${formatDuration(metrics.slowest.durationMs)}.`}
        </p>
      ) : null}
      <div className={styles.tableWrap}>
        <table className={styles.table}>
          <thead>
            <tr>
              <th scope="col">Cenário</th>
              <th scope="col">Estado</th>
              <th scope="col">Passos</th>
              <th scope="col">Tempo</th>
            </tr>
          </thead>
          <tbody>
            {metrics.scenarios.map((scenario) => (
              <tr key={scenario.id}>
                <td>{scenario.title}</td>
                <td>
                  <StatusChip tone={scenarioTone(scenario.state)}>{scenarioStateLabel(scenario.state)}</StatusChip>
                </td>
                <td>{scenario.steps}</td>
                <td>{formatDuration(scenario.durationMs)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </SectionCard>
  );
}
