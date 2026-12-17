import type { PipelineStep, PipelineSyncItem, PipelineTask } from '@/shared/schema/pipeline';

import { currentStage, STAGE_STEPS, type CycleStage, type StageId, type StageState } from './cycle-stages';

/**
 * O painel de execução lê só o que o motor registrou: passos, transições e artefatos. Não há percentual de tempo nem estimativa, porque o
 * motor não sabe quanto cada passo leva; o que ele sabe é quantos passos já terminaram e quando cada coisa aconteceu.
 */
export type ExecutionStatus = 'waiting' | 'running' | 'attention' | 'blocked' | 'failed' | 'done';

export type ExecutionActorId = PipelineStep['owner'];

/** `now`: a vez de quem é o passo atual; `waiting`: ainda não é a vez; `done`: tudo que cabia a quem foi feito; `none`: nada deste ator na tarefa. */
export type ExecutionActorState = 'now' | 'waiting' | 'done' | 'none';

export interface ExecutionActor {
  id: ExecutionActorId;
  state: ExecutionActorState;
  stepsDone: number;
  stepsTotal: number;
  /** O último registro deste ator na trilha da tarefa; `null` quando ele ainda não registrou nada. */
  lastSignalAt: string | null;
}

export interface ExecutionStageRow {
  id: StageId;
  title: string;
  state: StageState;
  stepsDone: number;
  /** Zero nas etapas que não são passos do contrato (QA e Entrega): o painel não mostra contagem. */
  stepsTotal: number;
  /** Só quando a etapa terminou e o motor carimbou o começo e o fim dos seus passos. */
  durationMs: number | null;
}

export interface ExecutionAlert {
  id: string;
  tone: 'warning' | 'danger';
  title: string;
  detail: string;
}

export interface ExecutionPanelModel {
  status: ExecutionStatus;
  stepsDone: number;
  stepsTotal: number;
  currentStage: Pick<CycleStage, 'id' | 'title'> | null;
  /** `stageTitle`: a etapa a que o passo pertence, que pode vir depois da etapa atual (o motor exige a ordem estrita dos 16 passos). */
  currentStep: {
    id: string;
    name: string;
    owner: ExecutionActorId;
    stageTitle: string | null;
    /** O passo é do Spock, mas ele só observa: espera um registro que outro precisa criar. "Vez do Spock" não quer dizer que ele age. */
    waitsForRecord: boolean;
  } | null;
  /** Desde que a tarefa entrou no ciclo até agora (ou até o último registro, se já terminou). `null` sem data válida. */
  elapsedMs: number | null;
  finished: boolean;
  /** O último registro na trilha da tarefa, de quem for: serve para fechar a duração de um ciclo terminado. */
  lastActivityAt: string | null;
  /**
   * O último sinal do agente ou da pessoa. As leituras do próprio Spock não contam: ele relê e registra sozinho ao abrir, e isso
   * não diz que alguém trabalhou na tarefa.
   */
  lastWorkSignalAt: string | null;
  actors: ExecutionActor[];
  stages: ExecutionStageRow[];
  alerts: ExecutionAlert[];
  evidence: { observed: number; declared: number };
}

export interface ExecutionPanelInput {
  task: PipelineTask;
  stages: readonly CycleStage[];
  syncItems?: readonly PipelineSyncItem[];
  /** O relógio entra de fora: o painel não lê `Date.now()`, para ser testável e para quem renderiza decidir quando recalcular. */
  now: number;
}

const ACTORS: readonly ExecutionActorId[] = ['engine', 'agent', 'person'];

const applicable = (step: PipelineStep) => step.applicability !== 'dismissed';
/** O que o ciclo conta como progresso: só os passos obrigatórios. Os opcionais pendentes não seguram uma etapa nem entram na conta. */
const required = (step: PipelineStep) => step.applicability === 'required';

function time(value: string | null): number | null {
  if (!value) return null;
  const parsed = Date.parse(value);
  return Number.isNaN(parsed) ? null : parsed;
}

function latest(values: readonly (string | null)[]): string | null {
  let best: { at: string; ms: number } | null = null;
  for (const value of values) {
    const ms = time(value);
    if (ms !== null && (!best || ms > best.ms)) best = { at: value!, ms };
  }
  return best?.at ?? null;
}

function pickCurrentStep(task: PipelineTask): PipelineStep | null {
  const ordered = [...task.steps].filter(applicable).sort((a, b) => a.order - b.order);
  const named = task.currentStep ? ordered.find((step) => step.id === task.currentStep) : undefined;
  return named ?? ordered.find((step) => step.state !== 'done' && step.state !== 'skipped') ?? null;
}

function stageDuration(task: PipelineTask, id: StageId): number | null {
  const steps = task.steps.filter((step) => STAGE_STEPS[id].includes(step.id) && applicable(step));
  const mandatory = steps.filter(required);
  if (mandatory.length === 0 || mandatory.some((step) => step.state !== 'done' && step.state !== 'skipped'))
    return null;
  const starts = steps.map((step) => time(step.startedAt)).filter((value): value is number => value !== null);
  const ends = steps.map((step) => time(step.finishedAt)).filter((value): value is number => value !== null);
  if (starts.length === 0 || ends.length === 0) return null;
  return Math.max(0, Math.max(...ends) - Math.min(...starts));
}

function stageRow(task: PipelineTask, stage: CycleStage): ExecutionStageRow {
  const own = task.steps.filter((step) => STAGE_STEPS[stage.id].includes(step.id) && required(step));
  return {
    id: stage.id,
    title: stage.title,
    state: stage.state,
    stepsDone: own.filter((step) => step.state === 'done').length,
    stepsTotal: own.length,
    durationMs: stageDuration(task, stage.id)
  };
}

function actorRow(task: PipelineTask, id: ExecutionActorId, current: PipelineStep | null): ExecutionActor {
  const own = task.steps.filter((step) => step.owner === id && required(step));
  const done = own.filter((step) => step.state === 'done' || step.state === 'skipped').length;
  const state: ExecutionActorState =
    own.length === 0 ? 'none' : done === own.length ? 'done' : current?.owner === id ? 'now' : 'waiting';
  // Só passo e artefato contam como sinal: a criação e o vínculo da tarefa são do próprio motor, não de quem trabalha nela.
  const signals = task.history
    .filter((entry) => entry.actor === id && (entry.kind === 'step' || entry.kind === 'artifact'))
    .map((entry) => entry.at);
  return {
    id,
    state,
    stepsDone: own.filter((step) => step.state === 'done').length,
    stepsTotal: own.length,
    lastSignalAt: latest(signals)
  };
}

/**
 * O passo pendente do Spock que a última leitura do motor deixou parado com um motivo (ou que não tem produtor): a vez é "do Spock",
 * mas ele não age, só espera que outro crie o registro. Sem o motivo não há o que afirmar: quase todo passo do motor fica pendente por
 * instantes até a próxima leitura, e isso não é um problema.
 */
function recordWait(current: PipelineStep, stages: readonly CycleStage[]): { reason: string } | null {
  if (current.owner !== 'engine' || current.state !== 'pending') return null;
  const row = stages.flatMap((stage) => stage.steps).find((item) => item.id === current.id);
  if (!row || !row.note) return null;
  return { reason: row.note };
}

function alertsOf(
  task: PipelineTask,
  current: PipelineStep | null,
  syncItems: readonly PipelineSyncItem[],
  stages: readonly CycleStage[]
) {
  const alerts: ExecutionAlert[] = [];
  for (const step of task.steps.filter(applicable)) {
    if (step.state === 'failed') {
      alerts.push({
        id: `failed-${step.id}`,
        tone: 'danger',
        title: `${step.name} não deu certo`,
        detail: step.stateReason ?? 'O motor não registrou o motivo.'
      });
    } else if (step.state === 'blocked') {
      alerts.push({
        id: `blocked-${step.id}`,
        tone: 'warning',
        title: `${step.name} está bloqueado`,
        detail: step.stateReason ?? 'O motor não registrou o motivo.'
      });
    }
  }
  for (const item of syncItems) {
    if (item.result === 'failed') {
      alerts.push({
        id: `sync-${item.source}-${item.stepId}`,
        tone: 'warning',
        title: `O Spock não conseguiu ler ${item.source}`,
        detail: item.detail ?? item.code ?? 'Sem detalhe do motor.'
      });
    }
  }
  const waiting = current ? (recordWait(current, stages)?.reason ?? null) : null;
  if (current && waiting) {
    alerts.push({
      id: `record-${current.id}`,
      tone: 'warning',
      title: `Esperando um registro: ${current.name}`,
      detail: `${waiting} Atualizar só relê o que já existe: se o registro não aparecer, ele precisa ser criado por quem executa este passo (o agente, uma análise por modelo ou você).`
    });
  }
  if (current?.owner === 'person' && task.status !== 'done') {
    alerts.push({
      id: `person-${current.id}`,
      tone: 'warning',
      title: 'Falta a sua decisão',
      detail: `${current.name} depende de você.`
    });
  }
  return alerts;
}

function statusOf(
  task: PipelineTask,
  stages: readonly CycleStage[],
  alerts: readonly ExecutionAlert[]
): ExecutionStatus {
  const steps = task.steps.filter(applicable);
  if (steps.some((step) => step.state === 'failed') || stages.some((stage) => stage.state === 'failed'))
    return 'failed';
  if (
    task.status === 'blocked' ||
    steps.some((step) => step.state === 'blocked') ||
    stages.some((stage) => stage.state === 'blocked')
  )
    return 'blocked';
  if (currentStage(stages) === null) return 'done';
  if (alerts.length > 0) return 'attention';
  if (steps.some((step) => step.state === 'running') || stages.some((stage) => stage.state === 'in_progress'))
    return 'running';
  return 'waiting';
}

/** Quantos dos passos obrigatórios o motor marcou como feitos: a única conta de "progresso" que o ciclo tem, a mesma dos detalhes de cada etapa. */
export function stepProgress(task: PipelineTask): { done: number; total: number } {
  const counted = task.steps.filter(required);
  return { done: counted.filter((step) => step.state === 'done').length, total: counted.length };
}

export function deriveExecutionPanel({ task, stages, syncItems = [], now }: ExecutionPanelInput): ExecutionPanelModel {
  const progress = stepProgress(task);
  const current = pickCurrentStep(task);
  const alerts = alertsOf(task, current, syncItems, stages);
  const status = statusOf(task, stages, alerts);
  const finished = status === 'done';
  const lastActivityAt = latest(task.history.map((entry) => entry.at));
  const actors = ACTORS.map((id) => actorRow(task, id, finished ? null : current));
  const started = time(task.createdAt);
  const ended = finished ? (time(lastActivityAt) ?? time(task.updatedAt)) : now;
  const stage = currentStage(stages);
  const live = task.artifacts.filter((artifact) => !artifact.superseded);

  return {
    status,
    stepsDone: progress.done,
    stepsTotal: progress.total,
    currentStage: stage ? { id: stage.id, title: stage.title } : null,
    currentStep:
      current && !finished
        ? {
            id: current.id,
            name: current.name,
            owner: current.owner,
            stageTitle: stages.find((item) => STAGE_STEPS[item.id].includes(current.id))?.title ?? null,
            waitsForRecord: recordWait(current, stages) !== null
          }
        : null,
    elapsedMs: started === null || ended === null ? null : Math.max(0, ended - started),
    finished,
    lastActivityAt,
    lastWorkSignalAt: latest(actors.filter((actor) => actor.id !== 'engine').map((actor) => actor.lastSignalAt)),
    actors,
    stages: stages.map((item) => stageRow(task, item)),
    alerts,
    evidence: {
      observed: live.filter((artifact) => artifact.basis === 'observed').length,
      declared: live.filter((artifact) => artifact.basis === 'declared').length
    }
  };
}

/** "menos de 1 min", "12 min", "1 h 05 min", "2 d 3 h": a precisão que cabe a quem só quer saber a ordem de grandeza. */
export function formatSpan(ms: number): string {
  const minutes = Math.floor(ms / 60_000);
  if (minutes < 1) return 'menos de 1 min';
  if (minutes < 60) return `${minutes} min`;
  const hours = Math.floor(minutes / 60);
  if (hours < 24) return `${hours} h ${String(minutes % 60).padStart(2, '0')} min`;
  return `${Math.floor(hours / 24)} d ${hours % 24} h`;
}

/** Quanto tempo atrás o instante aconteceu, no mesmo formato; instante no futuro (relógios diferentes) vira "agora". */
export function formatAgo(at: string, now: number): string | null {
  const ms = time(at);
  if (ms === null) return null;
  return now - ms < 60_000 ? 'agora' : `há ${formatSpan(now - ms)}`;
}
