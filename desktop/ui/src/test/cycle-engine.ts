import progressFixture from '@contracts/fixtures/golden/pipeline-task-progress.json';
import rejectFixture from '@contracts/fixtures/golden/pipeline-decision-reject.json';
import tracesFixture from '@contracts/fixtures/timeline/traces.json';

import type { EngineClient } from '@/shared/api';
import type { IterationView } from '@/shared/schema/delivery-decision';
import { pipelineTaskResultSchema, type PipelineArtifact, type PipelineTask } from '@/shared/schema/pipeline';
import { iterationsResultSchema } from '@/shared/schema/delivery-decision';

import type { Handlers } from './fake-hub-engine';

const parsed = pipelineTaskResultSchema.parse(progressFixture);

/** O retrato do motor com a Entrada feita e o resto pendente: a base de todos os cenários da tela do ciclo. */
export const baseTask: PipelineTask = parsed.task;
export const baseReadiness = parsed.readiness;
export const baseIterations: IterationView = iterationsResultSchema.parse(rejectFixture).iterations;
export const noDecisions: IterationView = { ...baseIterations, iteration: 1, decisions: [], exhausted: false };
export const traces = tracesFixture;

type StepPatch = Partial<PipelineTask['steps'][number]>;

export function withSteps(task: PipelineTask, patches: Record<string, StepPatch>): PipelineTask {
  return { ...task, steps: task.steps.map((step) => (patches[step.id] ? { ...step, ...patches[step.id] } : step)) };
}

export function withArtifacts(task: PipelineTask, artifacts: Partial<PipelineArtifact>[]): PipelineTask {
  const first = task.artifacts[0]!;
  return {
    ...task,
    artifacts: [
      ...task.artifacts,
      ...artifacts.map((artifact, index) => ({ ...first, id: `x${index}`, ref: `ref-${index}`, ...artifact }))
    ]
  };
}

/** Marca como concluídos os passos pedidos (e só eles). */
export function done(task: PipelineTask, ...ids: string[]): PipelineTask {
  return withSteps(task, Object.fromEntries(ids.map((id) => [id, { state: 'done' as const }])));
}

/** O motor atual produz todos os passos; quando um passo volta a ficar sem produtor, o motor o diz assim (`feed: 'no_producer'`). */
export function withoutProducer(...ids: string[]): typeof baseReadiness {
  return baseReadiness.map((item) => (ids.includes(item.stepId) ? { ...item, feed: 'no_producer' } : item));
}

export interface CycleEngineOptions {
  task?: PipelineTask;
  readiness?: typeof baseReadiness;
  iterations?: IterationView | (() => never);
  handlers?: Handlers;
}

/**
 * O motor que a tela do ciclo enxerga: a tarefa, as decisões e os rastros. Cada chamada fica registrada para os testes dizerem o que
 * a tela leu e, principalmente, o que ela NÃO leu antes de a pessoa abrir uma etapa.
 */
export function fakeCycleEngine({
  task = baseTask,
  readiness = baseReadiness,
  iterations = noDecisions,
  handlers = {}
}: CycleEngineOptions = {}) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const table: Handlers = {
    'pipeline.task.sync': () => ({ task, readiness, items: [] }),
    'pipeline.task.get': () => ({ task, readiness }),
    'pipeline.task.list': () => ({
      tasks: [
        {
          taskId: task.taskId,
          key: task.key,
          kind: task.classification.kind,
          risk: task.classification.risk,
          status: task.status,
          currentStep: task.currentStep,
          branch: task.branch,
          pullRequest: task.pullRequest,
          requiredDone: 1,
          requiredTotal: 9,
          updatedAt: task.updatedAt
        }
      ]
    }),
    'pipeline.decision.get': () => {
      if (typeof iterations === 'function') return iterations();
      return { iterations };
    },
    // A tarefa ainda não foi avaliada: a tela do ciclo mostra o convite para avaliar e não pergunta nada.
    'task.readiness.get': () => ({
      projectId: 'p-000000000001',
      taskKey: task.key,
      title: null,
      summary: null,
      state: 'not_assessed',
      reason: { code: 'READINESS_NOT_EVALUATED', message: 'A tarefa ainda não foi avaliada.' },
      blockingOpen: 0,
      optionalOpen: 0,
      round: null,
      history: [],
      modelConfigured: false
    }),
    'timeline.traces': () => traces,
    ...handlers
  };
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params });
      const handler = table[method];
      if (!handler) throw new Error(`Método sem resposta no dublê: ${method}`);
      return schema.parse(handler(params));
    },
    async onEvent() {
      return () => {};
    }
  };
  return { client, calls, methods: () => calls.map((call) => call.method) };
}
