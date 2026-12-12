import type { EngineClient } from '@/shared/api';
import {
  assessmentViewSchema,
  handoffPrepareResultSchema,
  handoffReportResultSchema,
  planSubmissionSchema,
  type AssessmentView,
  type HandoffDraftPlan,
  type HandoffPrepareResult,
  type HandoffReportLink,
  type PlanSubmission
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
