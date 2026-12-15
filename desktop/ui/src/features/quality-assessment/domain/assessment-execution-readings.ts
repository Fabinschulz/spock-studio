import type { AssessmentExecution } from '@/shared/schema';
import { plural } from '@/shared/utils';

import { executionMetrics, formatDuration } from './metrics';
import { FAILURE_CLASS_ORDER, executionStateLabel, failureClassLabel } from './labels';
import { failureCounts } from './timeline';

/** Frase de um olhar sobre a ultima corrida gravada desta avaliacao. */
export function executionGlanceSummary(execution: AssessmentExecution): string {
  const { totals, state } = execution;
  const parts = [
    `estado ${executionStateLabel(state).toLowerCase()}`,
    `${totals.passed} passaram`,
    `${totals.failed} falharam`
  ];
  if (totals.blocked > 0) parts.push(`${totals.blocked} bloqueados`);
  if (totals.inconclusive > 0) parts.push(`${totals.inconclusive} sem conclusao`);
  if (totals.notRun > 0) parts.push(`${totals.notRun} nao rodaram`);
  const metrics = executionMetrics(execution);
  if (metrics.steps > 0) {
    parts.push(`${metrics.steps} passos (${formatDuration(metrics.stepsMs)})`);
  }
  return `${parts.join('; ')}.`;
}

export function totalsScenarioCount(execution: AssessmentExecution): number {
  const { totals } = execution;
  return totals.passed + totals.failed + totals.blocked + totals.inconclusive + totals.notRun;
}

export function failureClassHintLine(execution: AssessmentExecution): string | null {
  const byClass = failureCounts(execution, FAILURE_CLASS_ORDER);
  if (byClass.length === 0) return null;
  return byClass.map((item) => `${failureClassLabel(item.failureClass).toLowerCase()} ${item.count}`).join(', ');
}

export function stepsReading(execution: AssessmentExecution): string {
  const metrics = executionMetrics(execution);
  if (metrics.steps === 0) return 'Nenhum passo registrado nesta execucao.';
  const slow = metrics.slowest
    ? ` O mais lento: ${metrics.slowest.scenarioTitle}, passo ${metrics.slowest.position} (${formatDuration(metrics.slowest.durationMs)}).`
    : '';
  return `${plural(metrics.steps, 'passo', 'passos')}, ${formatDuration(metrics.stepsMs)} no total; media ${formatDuration(metrics.averageStepMs)}.${slow}`;
}
