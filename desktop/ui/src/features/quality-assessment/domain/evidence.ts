import type { AssessmentExecution } from '@/shared/schema';

import { stepStateLabel } from './labels';
import { STEP_KIND_LABELS } from './plan-draft';

type Scenario = AssessmentExecution['scenarios'][number];
type Evidence = Scenario['evidence'][number];

/** As imagens da tela deste cenário, na ordem dos passos. Retrato de texto e resultado de API não entram. */
export function screenshotsOf(scenario: Scenario): Evidence[] {
  return scenario.evidence.filter((item) => item.kind === 'screenshot').sort((a, b) => a.stepIndex - b.stepIndex);
}

/**
 * A imagem que mostra a página no passo: a do próprio passo, ou a mais recente antes dele. O motor não repete uma imagem igual à do passo
 * anterior, então um passo sem imagem própria viu a mesma tela. Antes da primeira imagem não há o que mostrar.
 */
export function imageAtStep(scenario: Scenario, stepIndex: number): { evidence: Evidence; own: boolean } | null {
  let found: Evidence | null = null;
  for (const item of screenshotsOf(scenario)) {
    if (item.stepIndex > stepIndex) break;
    found = item;
  }
  return found ? { evidence: found, own: found.stepIndex === stepIndex } : null;
}

export interface StepLogRow {
  index: number;
  kind: string;
  state: string;
  stateLabel: string;
  tone: 'success' | 'danger' | 'warning' | 'neutral';
  durationMs: number;
  detail: string | null;
}

const toneOfStep = (state: string): StepLogRow['tone'] => {
  if (state === 'done') return 'success';
  if (state === 'unmet' || state === 'failed') return 'danger';
  if (state === 'blocked') return 'warning';
  return 'neutral';
};

/** O passo a passo do cenário como o motor o viu: o que cada passo fez, como terminou e quanto levou, até a conclusão. */
export function stepLog(scenario: Scenario): StepLogRow[] {
  return scenario.steps.map((step) => ({
    index: step.index,
    kind: STEP_KIND_LABELS[step.kind] ?? step.kind,
    state: step.state,
    stateLabel: stepStateLabel(step.state),
    tone: toneOfStep(step.state),
    durationMs: step.durationMs,
    detail: step.detail ?? step.code ?? null
  }));
}

/** O passo que a pessoa vê primeiro: o primeiro que não deu certo, ou o último, que é onde o cenário chegou. */
export function defaultStep(scenario: Scenario): number {
  const failed = scenario.steps.find((step) => step.state !== 'done' && step.state !== 'skipped');
  return failed?.index ?? Math.max(0, scenario.steps.length - 1);
}

export function formatDuration(ms: number): string {
  if (ms < 1000) return `${ms} ms`;
  return `${(ms / 1000).toFixed(1).replace('.', ',')} s`;
}
