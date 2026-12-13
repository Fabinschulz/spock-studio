import type { PipelineArtifact, PipelineStep, PipelineTask } from '@/shared/schema/pipeline';

export type StepFeedKind = 'observed' | 'declared' | 'none';

export interface StepRow {
  id: string;
  name: string;
  state: PipelineStep['state'];
  applicable: boolean;
  /** Quem alimentou o passo: o Spock leu o registro (`observed`), o agente afirmou (`declared`) ou ainda ninguém registrou nada (`none`). */
  feed: StepFeedKind;
}

export interface TaskSummary {
  rows: StepRow[];
  total: number;
  done: number;
  pending: number;
  skipped: number;
  observed: number;
  declared: number;
}

function liveArtifact(task: PipelineTask, step: PipelineStep): PipelineArtifact | null {
  const mine = task.artifacts.filter((artifact) => artifact.stepId === step.id && artifact.kind === step.output);
  return mine.findLast((artifact) => !artifact.superseded) ?? null;
}

/** Conta o que a tarefa tem agora. Passo dispensado não entra na conta: ele não é trabalho que falta. */
export function summarizeTask(task: PipelineTask): TaskSummary {
  const rows = [...task.steps]
    .sort((a, b) => a.order - b.order)
    .map<StepRow>((step) => {
      const artifact = liveArtifact(task, step);
      return {
        id: step.id,
        name: step.name,
        state: step.state,
        applicable: step.applicability !== 'dismissed',
        feed: artifact ? artifact.basis : 'none'
      };
    });
  const counted = rows.filter((row) => row.applicable);
  return {
    rows,
    total: counted.length,
    done: counted.filter((row) => row.state === 'done').length,
    pending: counted.filter((row) => row.state !== 'done' && row.state !== 'skipped').length,
    skipped: counted.filter((row) => row.state === 'skipped').length,
    observed: counted.filter((row) => row.feed === 'observed').length,
    declared: counted.filter((row) => row.feed === 'declared').length
  };
}

export const FEED_LABEL: Record<StepFeedKind, string> = {
  observed: 'Visto pelo Spock',
  declared: 'Declarado pelo agente',
  none: 'Sem registro'
};

export const STATE_LABEL: Record<PipelineStep['state'], string> = {
  pending: 'Pendente',
  running: 'Em andamento',
  done: 'Concluído',
  blocked: 'Bloqueado',
  failed: 'Falhou',
  skipped: 'Dispensado'
};
