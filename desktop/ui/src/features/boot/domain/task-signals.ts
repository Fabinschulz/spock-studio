import type { LinkedItem, OpenWorkItem, PipelineTaskSummary, WorkspaceEntry } from '@/shared/schema';
import type { Tone } from '@mariliz/ui-kit';

/**
 * O que o Spock já sabe da tarefa, tirado só do que ele já guarda: o pull request que a sincronização achou, a worktree de tarefa criada
 * por ele e as execuções ligadas à tarefa. Sem dado, não há selo: ausência de selo não diz "nada foi feito", só "não há registro".
 */
export interface TaskSignal {
  id: 'pullRequest' | 'environment' | 'run' | 'blocked' | 'cycle';
  label: string;
  tone: Tone;
}

/** O que a tela leu além da lista; nulo quando a leitura falhou ou ainda não chegou, e então nenhum selo daquela origem aparece. */
export interface TaskSignalSources {
  workspaces: readonly WorkspaceEntry[] | null;
  runs: readonly LinkedItem[] | null;
  /** As tarefas do ciclo tarefa → PR (EP-7): o estado que o motor guarda, sem inferir de outra fonte. */
  pipeline: readonly PipelineTaskSummary[] | null;
}

export const NO_SIGNAL_SOURCES: TaskSignalSources = { workspaces: null, runs: null, pipeline: null };

const JIRA_KEY = /^[A-Za-z][A-Za-z0-9]*-\d+$/;
const escape = (text: string) => text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');

/** Sem letra ou dígito colado dos lados: APP-12 não é APP-123 nem XAPP-12. Só chave no formato do Jira: "45" aparece em qualquer branch. */
export function mentionsKey(text: string, key: string): boolean {
  if (!JIRA_KEY.test(key)) return false;
  return new RegExp(`(?<![A-Za-z0-9])${escape(key)}(?![0-9])`, 'i').test(text);
}

const PR_STATE: Record<string, { label: string; tone: Tone }> = {
  draft: { label: 'rascunho', tone: 'neutral' },
  open: { label: 'aberto', tone: 'info' },
  merged: { label: 'mergeado', tone: 'success' },
  closed: { label: 'fechado', tone: 'neutral' }
};

const ACTIVE_RUN = new Set(['awaiting_approval', 'running', 'validating']);
const DONE_RUN = new Set(['completed', 'completed_with_limitations']);

const CYCLE: Record<PipelineTaskSummary['status'], { label: string; tone: Tone }> = {
  open: { label: 'Em andamento no ciclo', tone: 'info' },
  blocked: { label: 'Bloqueada no ciclo', tone: 'warning' },
  done: { label: 'Ciclo concluído', tone: 'success' }
};

function cycleSignal(task: PipelineTaskSummary): TaskSignal {
  const { label, tone } = CYCLE[task.status];
  const progress = `${task.requiredDone} de ${task.requiredTotal} passos`;
  return {
    id: 'cycle',
    label: task.currentStep ? `${label}: ${task.currentStep} (${progress})` : `${label} (${progress})`,
    tone
  };
}

export function signalsOf(item: OpenWorkItem, sources: TaskSignalSources): TaskSignal[] {
  const signals: TaskSignal[] = [];
  const blockers = item.blockedBy ?? [];
  if (blockers.length > 0)
    signals.push({ id: 'blocked', label: `Bloqueada por ${blockers.join(', ')}`, tone: 'warning' });

  if (item.pullRequest) {
    const state = PR_STATE[item.pullRequest.state] ?? { label: item.pullRequest.state, tone: 'neutral' as Tone };
    signals.push({ id: 'pullRequest', label: `PR #${item.pullRequest.number} ${state.label}`, tone: state.tone });
  }

  const cycle = sources.pipeline?.find((task) => task.key === item.key);
  if (cycle) signals.push(cycleSignal(cycle));

  const environment = sources.workspaces?.find(
    (workspace) => workspace.state === 'ready' && mentionsKey(workspace.branch, item.key)
  );
  if (environment) signals.push({ id: 'environment', label: 'Ambiente de tarefa criado', tone: 'info' });

  const runs =
    sources.runs?.find((linked) => linked.provider === item.source && linked.externalId === item.key)?.runs ?? [];
  if (runs.some((run) => ACTIVE_RUN.has(run.state)))
    signals.push({ id: 'run', label: 'Execução em andamento', tone: 'info' });
  else if (runs.some((run) => DONE_RUN.has(run.state)))
    signals.push({ id: 'run', label: 'Já executada no Spock', tone: 'success' });
  else if (runs.length > 0) signals.push({ id: 'run', label: 'Execução sem conclusão', tone: 'warning' });
  return signals;
}
