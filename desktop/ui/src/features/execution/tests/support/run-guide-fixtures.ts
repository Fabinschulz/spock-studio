import type { ProjectTaskDelivery, TaskPullRequest, TimelineEvent, WorkflowSnapshot } from '@/shared/schema';

import type { deriveGuide, GuideInput } from '../../domain/run-guide';

type Result = WorkflowSnapshot['result'];

export const pr = (over: Partial<TaskPullRequest> = {}): TaskPullRequest => ({
  source: 'github',
  number: '11',
  title: 'APP-123 Corrigir timeout',
  state: 'open',
  url: 'https://example.test/pull/11',
  headBranch: 'spock/app-123-corrigir-timeout',
  baseBranch: 'master',
  updatedAt: '2026-12-10T12:00:00+00:00',
  matchedBy: 'branch',
  mergeableState: 'clean',
  changedFiles: 3,
  checks: null,
  reviews: { approved: 1, changesRequested: 0, pending: 0 },
  ...over
});

export const deliveryOf = (pullRequests: TaskPullRequest[], limitations: string[] = []): ProjectTaskDelivery => ({
  projectId: 'p-1',
  generatedAt: '2026-12-10T12:00:00+00:00',
  complete: true,
  hasPullRequestSource: true,
  pullRequests,
  limitations
});

export const ev = (seq: number, type: string, data: Record<string, unknown> = {}): TimelineEvent => ({
  seq,
  type,
  data
});
export const started = (agentId: string) => ev(0, 'agent.started', { agentId });
export const completed = (agentId: string) => ev(0, 'agent.completed', { agentId });

export const base = (over: Partial<GuideInput> = {}): GuideInput => ({
  events: [],
  state: 'running',
  result: null,
  request: null,
  pendingActions: 0,
  ...over
});

export const result = (over: Partial<NonNullable<Result>> = {}): NonNullable<Result> => ({
  kind: 'workflow',
  summary: '3 etapa(s).',
  evidence: [],
  limitations: [],
  ...over
});

export const states = (guide: ReturnType<typeof deriveGuide>) =>
  Object.fromEntries(guide.journey.map((s) => [s.id, s.state]));

/** Uma análise que terminou com o impacto avaliado: o ponto de partida das telas de entrega e do agente. */
export const finishedAnalysis = (over: Partial<GuideInput> = {}): GuideInput =>
  base({
    state: 'completed_with_limitations',
    events: [started('architecture'), completed('architecture')],
    result: result({ impact: { schema: 'engineering.impact.v1', areas: ['servico'], risks: [], evidence: [] } }),
    ...over
  });

/** O mesmo, com um trecho de evidência: o que a lista de ações e os chips resumem. */
export const finishedWithEvidence = (over: Partial<GuideInput> = {}): GuideInput =>
  base({
    state: 'completed_with_limitations',
    events: [started('architecture'), completed('architecture')],
    result: result({
      evidence: [{ filePath: 'a.md', excerpt: 'x', chunkId: 'a.md#1' }],
      impact: { schema: 'engineering.impact.v1', areas: ['servico'], risks: [], evidence: [] }
    }),
    ...over
  });
