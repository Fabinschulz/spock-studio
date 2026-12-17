import type { PipelineArtifact, PipelineStep, PipelineTask } from '@/shared/schema/pipeline';

export type StepFeedKind = 'observed' | 'declared' | 'none';

/**
 * Os passos que o Spock não lê de registro nenhum, com o motivo, para a tela não sugerir que ele os observa. Hoje não há nenhum: viabilidade e plano técnico
 * ganharam regra escrita no motor (`feasibility-rules/1`, `tech-plan-rules/1`) e, quando a regra não tem de onde ler, o motivo vem da sincronização. Fica para o
 * dia em que um passo nascer sem fonte.
 */
export const NO_SPOCK_SOURCE: Readonly<Record<string, string>> = {};

export interface StepRow {
  id: string;
  name: string;
  state: PipelineStep['state'];
  applicable: boolean;
  /** Quem alimentou o passo: o Spock leu o registro (`observed`), o agente afirmou (`declared`) ou ainda ninguém registrou nada (`none`). */
  feed: StepFeedKind;
  /** O motivo de o Spock não ter produtor para o passo, enquanto ninguém o registrou; `null` nos demais. */
  noSource: string | null;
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
        feed: artifact ? artifact.basis : 'none',
        noSource: !artifact && step.state !== 'done' ? (NO_SPOCK_SOURCE[step.id] ?? null) : null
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

/**
 * O motor já registrou que a tarefa foi levada ao agente (`agent_handoff`, ainda vigente). É a prova que sobrevive a limpar o armazenamento do
 * navegador ou a abrir uma execução antiga, que a marca local (só as últimas execuções) não dá.
 */
export function handoffRecordedIn(task: PipelineTask | null | undefined): boolean {
  return task?.artifacts.some((artifact) => artifact.kind === 'agent_handoff' && !artifact.superseded) ?? false;
}

/**
 * O ciclo já tem a Implementação concluída: o Spock leu o commit na branch da tarefa, ou o agente declarou a mudança. Quem escreveu o
 * código é sempre o agente; isto só diz que a tela não deve mais oferecer "Implementar com o agente".
 */
export function implementationDoneIn(task: PipelineTask | null | undefined): boolean {
  return task?.steps.some((step) => step.id === 'implementation' && step.state === 'done') ?? false;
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
