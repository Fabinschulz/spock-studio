import type { EngineClient } from '@/shared/api';
import {
  assessmentViewSchema,
  executionResultSchema,
  handoffPrepareResultSchema,
  handoffReportResultSchema,
  planSubmissionSchema,
  publicationListResultSchema,
  publicationTargetsResultSchema,
  type AssessmentExecution,
  type AssessmentView,
  type HandoffDraftPlan,
  type HandoffPrepareResult,
  type HandoffReportLink,
  type PlanSubmission,
  type Publication,
  type PublicationTarget
} from '@/shared/schema';
/**
 * Lê a worktree da tarefa (git só leitura, arquivos de modelo, mapa de rotas e o texto do ticket já sincronizado) e devolve o que o QA precisa.
 * Nada aqui executa o navegador, instala dependência, inicia a aplicação ou publica no provedor.
 */
export function prepareQaHandoff(
  client: EngineClient,
  ref: { projectId: string; branch: string }
): Promise<HandoffPrepareResult> {
  const params = { projectId: ref.projectId, branch: ref.branch };
  return client.request('quality.handoff.prepare', params, handoffPrepareResultSchema);
}

/** Cria a avaliação no ambiente escolhido e guarda o rascunho do plano nela. Executar continua pedindo a aprovação do plano, pelo hash. */
export async function createAssessmentFromHandoff(
  client: EngineClient,
  projectId: string,
  environment: { kind: string; baseUrl: string },
  draftPlan: HandoffDraftPlan | null
): Promise<{ view: AssessmentView; plan: PlanSubmission | null }> {
  const view = await client.request(
    'quality.assessment.create',
    { projectId, environment: { ...environment, allowedOrigins: [], readOnlyOrigins: [], allowPrivateNetwork: false } },
    assessmentViewSchema
  );
  if (!draftPlan || draftPlan.scenarios.length === 0) return { view, plan: null };
  const plan = await client.request(
    'quality.assessment.plan.set',
    { projectId, assessmentId: view.assessment.id, plan: draftPlan },
    planSubmissionSchema
  );
  return { view, plan };
}

/** Liga à tarefa o relatório da última execução da avaliação: só o hash e a referência entram no registro da tarefa. */
export async function linkQaReport(
  client: EngineClient,
  ref: { projectId: string; taskId?: string | null; key?: string | null; assessmentId: string }
): Promise<HandoffReportLink> {
  const params = {
    projectId: ref.projectId,
    assessmentId: ref.assessmentId,
    ...(ref.taskId ? { taskId: ref.taskId } : {}),
    ...(ref.key ? { key: ref.key } : {})
  };
  return (await client.request('quality.handoff.report', params, handoffReportResultSchema)).link;
}

/** O que o fluxo dos testes de interface mostra, lido do que o motor já gravou. Cada parte falha sozinha: uma leitura que falha vira `null`, não esconde as outras. */
export interface QaFlowReading {
  assessment: AssessmentView['assessment'] | null;
  execution: AssessmentExecution | null;
  publications: Publication[];
  /** `null`: não deu para consultar as conexões. */
  targets: PublicationTarget[] | null;
}

const quietly = <T>(read: Promise<T>): Promise<T | null> => read.catch(() => null);

/** Só leitura. Sem avaliação ligada à tarefa, só as conexões de publicação são consultadas. */
export async function readQaFlow(
  client: EngineClient,
  ref: { projectId: string; assessmentId: string | null }
): Promise<QaFlowReading> {
  const { projectId, assessmentId } = ref;
  const targets = quietly(
    client.request('quality.publication.targets', { projectId }, publicationTargetsResultSchema).then((r) => r.targets)
  );
  if (!assessmentId) return { assessment: null, execution: null, publications: [], targets: await targets };

  const [view, executionResult, publications, resolvedTargets] = await Promise.all([
    quietly(client.request('quality.assessment.detail', { projectId, assessmentId }, assessmentViewSchema)),
    quietly(client.request('quality.assessment.execution', { projectId, assessmentId }, executionResultSchema)),
    quietly(
      client
        .request('quality.publication.list', { projectId, assessmentId }, publicationListResultSchema)
        .then((r) => r.publications)
    ),
    targets
  ]);
  return {
    assessment: view?.assessment ?? null,
    execution: executionResult?.execution ?? null,
    publications: publications ?? [],
    targets: resolvedTargets
  };
}
