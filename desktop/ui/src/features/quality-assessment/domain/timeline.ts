import type { AssessmentExecution } from '@/shared/schema';

import { scenarioStateLabel, stepStateLabel } from './labels';

type TimelineEvent = NonNullable<AssessmentExecution['timeline']>[number];

export interface TimelineRow {
  key: string;
  at: string;
  text: string;
  /** Pausa, retomada, falha e fim: o que a pessoa procura ao ler a linha. */
  tone: 'neutral' | 'danger' | 'warning' | 'success';
}

const RUN_END: Record<string, string> = {
  cancelled: 'A execução foi cancelada',
  interrupted: 'A execução foi interrompida',
  failed: 'A execução não chegou a rodar cenário'
};

function titleOf(execution: AssessmentExecution, scenarioId: string | null | undefined): string {
  if (!scenarioId) return '';
  return execution.scenarios.find((scenario) => scenario.scenarioId === scenarioId)?.title ?? scenarioId;
}

function describe(execution: AssessmentExecution, event: TimelineEvent): TimelineRow['text'] {
  const name = titleOf(execution, event.scenarioId);
  const code = event.code ? ` (${event.code})` : '';
  switch (event.kind) {
    case 'run_started':
      return 'A execução começou.';
    case 'scenario_started':
      return `O cenário "${name}" começou.`;
    case 'step_finished':
      return `Passo ${(event.stepIndex ?? 0) + 1} do cenário "${name}": ${stepStateLabel(event.state ?? '').toLowerCase()}${code}.`;
    case 'scenario_finished':
      return `O cenário "${name}" terminou: ${scenarioStateLabel(event.state ?? '').toLowerCase()}${code}.`;
    case 'paused':
      return 'A pessoa pausou a execução.';
    case 'resumed':
      return 'A pessoa retomou a execução.';
    case 'run_finished':
      return `${RUN_END[event.state ?? ''] ?? 'A execução terminou'}${code}.`;
    default:
      return event.kind;
  }
}

function toneOf(event: TimelineEvent): TimelineRow['tone'] {
  if (event.kind === 'paused' || event.kind === 'resumed') return 'warning';
  if (event.state === 'unmet' || event.state === 'failed') return 'danger';
  if (event.state === 'blocked' || event.state === 'inconclusive') return 'warning';
  return 'neutral';
}

/**
 * Os fatos da execução na ordem do motor. Passo que deu certo fica de fora: está na tabela do cenário, e a linha fica curta o bastante
 * para mostrar onde a execução parou, falhou ou esperou a pessoa. É a mesma regra do relatório.
 */
export function timelineRows(execution: AssessmentExecution): TimelineRow[] {
  return (execution.timeline ?? [])
    .filter((event) => !(event.kind === 'step_finished' && event.state === 'done'))
    .map((event, index) => ({
      key: `${index}-${event.at}-${event.kind}`,
      at: event.at,
      text: describe(execution, event),
      tone: toneOf(event)
    }));
}

/** Cenários que não passaram, contados por tipo de problema, na ordem fixa do motor. */
export function failureCounts(
  execution: AssessmentExecution,
  order: readonly string[]
): { failureClass: string; count: number }[] {
  return order
    .map((failureClass) => ({
      failureClass,
      count: execution.scenarios.filter((scenario) => scenario.failureClass === failureClass).length
    }))
    .filter((item) => item.count > 0);
}
