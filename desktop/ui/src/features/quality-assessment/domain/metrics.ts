import type { AssessmentExecution } from '@/shared/schema';

export interface ScenarioMetrics {
  id: string;
  title: string;
  state: string;
  steps: number;
  /** Soma do tempo dos passos deste cenário. */
  durationMs: number;
}

export interface SlowestStep {
  scenarioTitle: string;
  /** Posição do passo no cenário, a partir de 1. */
  position: number;
  kind: string;
  durationMs: number;
}

/** O que a execução mediu, tirado só do registro gravado: não há número que o motor não tenha medido. */
export interface ExecutionMetrics {
  scenarios: ScenarioMetrics[];
  steps: number;
  /** Passos que não terminaram como feitos: expectativa não cumprida, bloqueio ou passo pulado. */
  stepsWithProblem: number;
  /** Soma do tempo dos passos que rodaram. */
  stepsMs: number;
  averageStepMs: number;
  slowest: SlowestStep | null;
}

export function executionMetrics(execution: AssessmentExecution): ExecutionMetrics {
  const scenarios: ScenarioMetrics[] = [];
  let steps = 0;
  let problems = 0;
  let total = 0;
  let ran = 0;
  let slowest: SlowestStep | null = null;
  for (const scenario of execution.scenarios) {
    let scenarioMs = 0;
    for (const step of scenario.steps) {
      steps += 1;
      if (step.state !== 'done') problems += 1;
      // Um passo pulado não rodou: o tempo dele é zero e não puxa a média para baixo.
      if (step.state === 'skipped') continue;
      ran += 1;
      scenarioMs += step.durationMs;
      if (slowest === null || step.durationMs > slowest.durationMs) {
        slowest = {
          scenarioTitle: scenario.title,
          position: step.index + 1,
          kind: step.kind,
          durationMs: step.durationMs
        };
      }
    }
    total += scenarioMs;
    scenarios.push({
      id: scenario.scenarioId,
      title: scenario.title,
      state: scenario.state,
      steps: scenario.steps.length,
      durationMs: scenarioMs
    });
  }
  return {
    scenarios,
    steps,
    stepsWithProblem: problems,
    stepsMs: total,
    averageStepMs: ran === 0 ? 0 : Math.round(total / ran),
    slowest
  };
}

/** Milissegundos até um segundo, segundos com uma casa depois disso. */
export function formatDuration(ms: number): string {
  if (ms < 1000) return `${Math.round(ms)} ms`;
  return `${(ms / 1000).toLocaleString('pt-BR', { maximumFractionDigits: 1, minimumFractionDigits: 1 })} s`;
}
