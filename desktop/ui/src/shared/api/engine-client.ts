import { runEventSchema, type RunEvent } from '@/shared/schema';
import type { ZodError, ZodType } from 'zod';

import { beginEngineRequest } from './engine-activity';

export class EngineError extends Error {
  constructor(
    readonly code: string,
    message: string
  ) {
    super(message);
    this.name = 'EngineError';
  }
}

export function errorMessage(error: unknown, fallback: string): string {
  return error instanceof EngineError ? error.message : fallback;
}

/**
 * Os métodos que a interface pode pedir ao motor. É a mesma lista que o host Rust deixa passar (`FRONTEND_METHODS` em
 * `desktop/host/src-tauri/src/protocol.rs`): um método fora dela seria recusado, então o compilador já o recusa aqui.
 */
export const ENGINE_METHODS = [
  'project.discover',
  'project.architecture',
  'harness.plan',
  'harness.apply',
  'harness.validate',
  'harness.revert',
  'harness.runs',
  'run.snapshot',
  'run.cancel',
  'run.list',
  'run.detail',
  'run.usage',
  'run.outcomes',
  'run.link',
  'run.unlink',
  'run.linked',
  'workflow.start',
  'workflow.resume',
  'model.status',
  'model.save',
  'model.remove',
  'model.default',
  'model.connection',
  'model.test',
  'model.purpose',
  'model.budget',
  'localmodel.status',
  'localmodel.pull',
  'localmodel.cancel',
  'localmodel.remove',
  'localmodel.activate',
  'localmodel.setAiProfile',
  'integration.catalog',
  'connection.list',
  'connection.create',
  'connection.test',
  'connection.rotate',
  'connection.disconnect',
  'connection.remove',
  'connection.reach',
  'connection.oauth.begin',
  'connection.oauth.cancel',
  'integration.list',
  'integration.link',
  'integration.configure',
  'integration.unlink',
  'integration.sync',
  'integration.history',
  'integration.workitem.prepare',
  'management.portfolio',
  'management.metrics',
  'management.forecast',
  'management.risks',
  'management.riskhistory',
  'management.report',
  'management.milestones',
  'management.workitems',
  'management.taskdelivery',
  'management.pullrequest.detail',
  'management.pullrequest.prepare',
  'management.pullrequest.confirm',
  'management.pullrequest.cancel',
  'management.evidence',
  'management.ask',
  'management.investigate',
  'management.portfolioevidence',
  'management.portfolioask',
  'decision.record',
  'decision.list',
  'decision.get',
  'knowledge.registry.propose',
  'knowledge.registry.list',
  'knowledge.registry.get',
  'knowledge.registry.approve',
  'knowledge.registry.reject',
  'knowledge.registry.invalidate',
  'knowledge.registry.publish.plan',
  'knowledge.registry.publish',
  'knowledge.registry.unpublish',
  'knowledge.registry.repository',
  'knowledge.registry.import',
  'knowledge.shared.check',
  'knowledge.shared.promote',
  'knowledge.shared.demote',
  'knowledge.shared.list',
  'knowledge.shared.get',
  'knowledge.shared.consumption',
  'knowledge.shared.consume',
  'modernization.plan',
  'modernization.decide',
  'engineering.profile',
  'engineering.analyze',
  'engineering.knowledge',
  'engineering.knowledge.refresh',
  'engineering.knowledge.refresh.status',
  'engineering.knowledge.map',
  'engineering.knowledge.graph',
  'engineering.knowledge.series',
  'engineering.knowledge.search',
  'engineering.knowledge.excerpts',
  'engineering.harness',
  'engineering.revisions',
  'engineering.harness_evals',
  'engineering.work_context',
  'engineering.blockers',
  'task.readiness.get',
  'task.readiness.evaluate',
  'task.readiness.answer',
  'task.readiness.dismiss',
  'engineering.catalog',
  'engineering.mcp',
  'engineering.policy',
  'timeline.read',
  'timeline.traces',
  'audit.read',
  'aitool.list',
  'agent.run',
  'agent.runtime.describe',
  'taskenv.status',
  'taskenv.harness',
  'taskenv.intelligence',
  'taskenv.agent',
  'repo.resolve',
  'repo.prepare',
  'repo.catalog',
  'repo.workspaces',
  'repo.discard',
  'repo.cleanup',
  'repo.autocleanup',
  'planning.analyze',
  'planning.adjust',
  'planning.get',
  'planning.versions',
  'planning.approve',
  'pipeline.task.create',
  'pipeline.task.get',
  'pipeline.task.list',
  'pipeline.task.advance',
  'pipeline.task.register',
  'pipeline.task.skip',
  'pipeline.task.reopen',
  'pipeline.task.open',
  'pipeline.task.sync',
  'pipeline.task.handoff',
  'pipeline.decision.approve',
  'pipeline.decision.requestChanges',
  'pipeline.decision.reject',
  'pipeline.decision.analyze',
  'pipeline.decision.get',
  'learning.lesson.propose',
  'learning.lesson.evaluate',
  'learning.lesson.version',
  'learning.lesson.promote',
  'learning.lesson.reject',
  'learning.lesson.get',
  'learning.lesson.list',
  'integration.preflight',
  'integration.attachment.interpret',
  'integration.attachment.get',
  'integration.attachment.list',
  'ide.connection',
  'ide.diagnostics',
  'ide.configure',
  'context.review',
  'context.promptBrief',
  'context.deliveries.list',
  'context.deliveries.get',
  'context.deliveries.effect',
  'context.taskContext',
  'search.executions.list',
  'search.executions.get',
  'search.executions.summary',
  'search.executions.clear',
  'search.preferences.get',
  'search.preferences.set',
  'search.evals.dataset',
  'search.evals.run',
  'search.evals.runs.list',
  'search.evals.runs.get',
  'search.evals.clear',
  'security.scan',
  'security.plan',
  'security.fix',
  'gitignore.plan',
  'gitignore.apply',
  'idea.draft',
  'idea.plan',
  'idea.save',
  'project.design',
  'project.scaffold',
  'cloud.catalog',
  'cloud.list',
  'cloud.create',
  'cloud.validate',
  'cloud.permissions',
  'cloud.remove',
  'cloud.links',
  'cloud.link',
  'cloud.configure',
  'cloud.unlink',
  'cloud.read',
  'cloud.login.begin',
  'cloud.login.cancel',
  'iac.runtime.status',
  'iac.runtime.offer',
  'iac.runtime.install',
  'iac.runtime.decline',
  'iac.runtime.remove',
  'iac.runtime.adopt',
  'iac.runtime.pin',
  'iac.layout',
  'iac.validate',
  'iac.plan',
  'iac.operations',
  'iac.operation',
  'iac.apply',
  'iac.state',
  'iac.state.resources',
  'iac.state.unlock',
  'iac.bootstrap.plan',
  'iac.bootstrap.save',
  'iac.architect.draft',
  'iac.architect.proposal',
  'iac.generate.options',
  'iac.generate.plan',
  'iac.generate.save',
  'iac.drift',
  'iac.cost.estimate',
  'iac.cost.plan',
  'iac.drift.schedule',
  'iac.drift.schedule.set',
  'boot.start',
  'boot.project',
  'boot.resume',
  'boot.list',
  'boot.detail',
  'boot.capabilities',
  'workspace.session.read',
  'workspace.session.append',
  'workspace.session.list',
  'workspace.session.create',
  'workspace.session.rename',
  'workspace.session.archive',
  'workspace.session.delete',
  'conversation.turn',
  'progress.cancel',
  'quality.review.start',
  'quality.review.list',
  'quality.review.detail',
  'quality.gates.list',
  'quality.checks.list',
  'quality.checks.authorize',
  'quality.checks.revoke',
  'quality.review.brief',
  'quality.finding.decide',
  'quality.delivery.decide',
  'quality.item.list',
  'quality.item.criteria',
  'quality.delivery.evaluate',
  'quality.assessment.create',
  'quality.assessment.check',
  'quality.assessment.list',
  'quality.assessment.detail',
  'quality.assessment.credentials.set',
  'quality.assessment.credentials.discard',
  'quality.assessment.cancel',
  'quality.assessment.remove',
  'quality.assessment.plan.set',
  'quality.assessment.plan.get',
  'quality.assessment.plan.proposal',
  'quality.assessment.report',
  'quality.assessment.history',
  'quality.assessment.run',
  'quality.assessment.execution',
  'quality.assessment.frame',
  'quality.assessment.evidence.image',
  'quality.assessment.package.preview',
  'quality.assessment.package.export',
  'quality.assessment.evidence.comments',
  'quality.assessment.evidence.comment.set',
  'quality.publication.targets',
  'quality.publication.preview',
  'quality.publication.confirm',
  'quality.publication.list',
  'quality.assessment.pause',
  'quality.assessment.map.scan',
  'quality.assessment.map.get',
  'quality.assessment.map.observe',
  'quality.assessment.regression',
  'quality.handoff.prepare',
  'quality.handoff.get',
  'quality.handoff.environment',
  'quality.handoff.report',
  'quality.assessment.data.get',
  'quality.assessment.data.target.set',
  'quality.assessment.data.target.clear',
  'quality.assessment.data.credentials.set',
  'quality.assessment.data.credentials.discard',
  'quality.assessment.data.schema',
  'quality.assessment.data.plan.set',
  'quality.assessment.data.plan.clear',
  'quality.assessment.data.cleanup',
  'database.list',
  'database.save',
  'database.remove',
  'database.check',
  'database.query',
  'database.schema',
  'database.explain',
  'permission.rule.list',
  'permission.rule.add',
  'permission.rule.revoke',
  'routine.list',
  'routine.get',
  'routine.save',
  'routine.delete',
  'routine.duplicate',
  'routine.setEnabled',
  'routine.run',
  'routine.templates',
  'routine.steps.catalog',
  'routine.fromTemplate',
  'settings.notifications.get',
  'settings.notifications.set',
  'settings.locale.get',
  'settings.locale.set',
  'settings.updates.get',
  'settings.updates.set',
  'settings.updates.check'
] as const;

export type EngineMethod = (typeof ENGINE_METHODS)[number];

export type EngineClient = {
  request<T>(method: EngineMethod, params: Record<string, unknown>, schema: ZodType<T>): Promise<T>;
  onEvent(handler: (event: RunEvent) => void): Promise<() => void>;
};

let counter = 0;

/**
 * O que o motor mandou e a interface não entende é desvio de contrato: fica registrado para quem desenvolve ver onde,
 * sem o valor recebido (pode ter conteúdo do projeto). A pessoa vê só a mensagem genérica.
 */
function warnContractDrift(what: string, error: ZodError) {
  const where = error.issues.map((issue) => `${issue.path.join('.') || '(raiz)'}: ${issue.message}`);
  console.warn(`[motor] ${what} fora do contrato`, where);
}

/** O host responde erro como `{ code, message }`; o resto vira uma falha genérica de comunicação. */
export function toEngineError(error: unknown): EngineError {
  if (typeof error === 'object' && error !== null && 'code' in error && 'message' in error) {
    return new EngineError(String(error.code), String(error.message));
  }
  return new EngineError('UNKNOWN', 'Não foi possível falar com o motor.');
}

export const tauriEngineClient: EngineClient = {
  async request(method, params, schema) {
    const { invoke } = await import('@tauri-apps/api/core');
    const envelope = { v: 1, kind: 'request', id: `ui-${++counter}`, method, params };

    let raw: unknown;
    const end = beginEngineRequest();
    try {
      raw = await invoke('engine_request', { envelope });
    } catch (error) {
      throw toEngineError(error);
    } finally {
      end();
    }

    const parsed = schema.safeParse(raw);
    if (!parsed.success) {
      warnContractDrift(`resposta de ${method}`, parsed.error);
      throw new EngineError('INVALID_RESPONSE', 'O motor respondeu num formato inesperado.');
    }
    return parsed.data;
  },

  async onEvent(handler) {
    const { listen } = await import('@tauri-apps/api/event');
    return listen<unknown>('engine_event', (event) => {
      const parsed = runEventSchema.safeParse(event.payload);
      if (parsed.success) handler(parsed.data);
      else warnContractDrift('evento', parsed.error);
    });
  }
};
