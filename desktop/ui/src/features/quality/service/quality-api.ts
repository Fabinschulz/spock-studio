import type { EngineClient } from '@/shared/api';
import {
  correctionBriefSchema,
  executionTracesSchema,
  checksListSchema,
  gatesListSchema,
  reviewItemCriteriaSchema,
  reviewItemListSchema,
  reviewListSchema,
  reviewResponseSchema,
  type CorrectionBrief,
  type TraceLessons,
  type ReviewSummary,
  type ReviewView
} from '@/shared/schema';
import { pipelineListResultSchema, type PipelineTaskSummary } from '@/shared/schema/pipeline';
import type { z } from 'zod';

export type GatesInfo = z.infer<typeof gatesListSchema>;
export type ChecksInfo = z.infer<typeof checksListSchema>;
export type ReviewItems = z.infer<typeof reviewItemListSchema>['result'];
export type ItemCriteria = z.infer<typeof reviewItemCriteriaSchema>['result'];

/** O item sincronizado de onde a revisão parte; o motor relê título e tipo, então só a referência vai. */
export interface ReviewItemRef {
  integrationId: string;
  key: string;
}

/** O que a pessoa pede além da revisão simples. Nada disso vai sem ela marcar. */
export interface ReviewRequest {
  useModel: boolean;
  requirements: string;
  gates: string[];
  gatesApproved: boolean;
  /** Envia a lista de pacotes e versões que a alteração acrescentou ou mudou a uma base pública de vulnerabilidades. */
  scanDependencies: boolean;
  /** Envia o texto das regras e skills do Harness que valem para a alteração ao provedor de IA, uma chamada a mais, à parte da revisão por modelo. */
  checkConformance: boolean;
  item: ReviewItemRef | null;
}

export const SIMPLE_REVIEW: ReviewRequest = {
  useModel: false,
  requirements: '',
  gates: [],
  gatesApproved: false,
  scanDependencies: false,
  checkConformance: false,
  item: null
};

export interface QualityApi {
  reviewWorkingTree(projectId: string, request: ReviewRequest): Promise<ReviewView>;
  /** Com `taskId`, a branch revisada é a do ambiente da tarefa e as verificações escolhidas rodam nele (limpo e na ponta da branch). */
  reviewBranch(projectId: string, base: string, request: ReviewRequest, taskId?: string): Promise<ReviewView>;
  /** As tarefas do projeto, para escolher o ambiente em que as verificações rodam. */
  tasks(projectId: string): Promise<PipelineTaskSummary[]>;
  reviewCommit(projectId: string, commit: string, request: ReviewRequest): Promise<ReviewView>;
  gates(projectId: string): Promise<GatesInfo>;
  /** O que o agente pode pedir ao Spock para rodar: autorizado pela pessoa, por projeto e por verificação. */
  checks(projectId: string): Promise<ChecksInfo>;
  authorizeCheck(projectId: string, gateId: string): Promise<ChecksInfo>;
  revokeCheck(projectId: string, gateId: string): Promise<ChecksInfo>;
  items(projectId: string, query: string): Promise<ReviewItems>;
  itemCriteria(projectId: string, item: ReviewItemRef): Promise<ItemCriteria>;
  list(projectId: string): Promise<ReviewSummary[]>;
  detail(projectId: string, reviewId: string): Promise<ReviewView>;
  decideFinding(
    projectId: string,
    reviewId: string,
    findingId: string,
    decision: string,
    justification?: string
  ): Promise<ReviewView>;
  decideDelivery(projectId: string, reviewId: string, decision: string, justification: string): Promise<ReviewView>;
  brief(projectId: string, reviewId: string): Promise<CorrectionBrief>;
  /** A métrica de lições do projeto; nula quando o registro de conhecimento não pôde ser lido. */
  lessons(projectId: string): Promise<TraceLessons | null>;
}

function options(request: ReviewRequest) {
  return {
    ...(request.useModel ? { useModel: true } : {}),
    ...(request.requirements.trim() ? { requirements: request.requirements.trim() } : {}),
    ...(request.gates.length > 0 ? { gates: request.gates, gatesApproved: request.gatesApproved } : {}),
    ...(request.scanDependencies ? { scanDependencies: true } : {}),
    ...(request.checkConformance ? { checkConformance: true } : {}),
    ...(request.item ? { item: request.item } : {})
  };
}

export function createQualityApi(client: EngineClient): QualityApi {
  return {
    reviewWorkingTree: (projectId, request) =>
      client.request(
        'quality.review.start',
        { projectId, mode: 'working_tree', ...options(request) },
        reviewResponseSchema
      ),
    reviewBranch: (projectId, base, request, taskId) =>
      client.request(
        'quality.review.start',
        { projectId, mode: 'branch', base, ...(taskId ? { taskId } : {}), ...options(request) },
        reviewResponseSchema
      ),
    tasks: async (projectId) =>
      (await client.request('pipeline.task.list', { projectId }, pipelineListResultSchema)).tasks,
    reviewCommit: (projectId, commit, request) =>
      client.request(
        'quality.review.start',
        { projectId, mode: 'commit', commit, ...options(request) },
        reviewResponseSchema
      ),
    gates: (projectId) => client.request('quality.gates.list', { projectId }, gatesListSchema),
    checks: (projectId) => client.request('quality.checks.list', { projectId }, checksListSchema),
    authorizeCheck: (projectId, gateId) =>
      client.request('quality.checks.authorize', { projectId, gateId }, checksListSchema),
    revokeCheck: (projectId, gateId) =>
      client.request('quality.checks.revoke', { projectId, gateId }, checksListSchema),
    items: async (projectId, query) =>
      (
        await client.request(
          'quality.item.list',
          { projectId, ...(query.trim() ? { query: query.trim() } : {}) },
          reviewItemListSchema
        )
      ).result,
    itemCriteria: async (projectId, item) =>
      (await client.request('quality.item.criteria', { projectId, ...item }, reviewItemCriteriaSchema)).result,
    list: async (projectId) => (await client.request('quality.review.list', { projectId }, reviewListSchema)).reviews,
    detail: (projectId, reviewId) =>
      client.request('quality.review.detail', { projectId, reviewId }, reviewResponseSchema),
    decideFinding: (projectId, reviewId, findingId, decision, justification) =>
      client.request(
        'quality.finding.decide',
        { projectId, reviewId, findingId, decision, ...(justification ? { justification } : {}) },
        reviewResponseSchema
      ),
    decideDelivery: (projectId, reviewId, decision, justification) =>
      client.request('quality.delivery.decide', { projectId, reviewId, decision, justification }, reviewResponseSchema),
    brief: async (projectId, reviewId) =>
      (await client.request('quality.review.brief', { projectId, reviewId }, correctionBriefSchema)).brief,
    // As lições são do projeto, não de uma sessão: uma sessão basta, as outras só pesariam na resposta.
    lessons: async (projectId) =>
      (await client.request('timeline.traces', { projectId, limit: 1 }, executionTracesSchema)).lessons
  };
}
