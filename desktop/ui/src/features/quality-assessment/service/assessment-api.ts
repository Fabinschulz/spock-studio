import type { EngineClient } from '@/shared/api';
import {
  assessmentListSchema,
  assessmentRemovedSchema,
  assessmentRunStartedSchema,
  assessmentViewSchema,
  cancelSchema,
  executionResultSchema,
  evidenceCommentSetResultSchema,
  evidenceCommentsResultSchema,
  evidenceImageSchema,
  packageExportResultSchema,
  packagePreviewResultSchema,
  frameResultSchema,
  historyResultSchema,
  pauseResultSchema,
  planProposalResultSchema,
  planResultSchema,
  publicationListResultSchema,
  publicationResultEnvelopeSchema,
  publicationTargetsResultSchema,
  planSubmissionSchema,
  regressionResultSchema,
  reportResultSchema,
  surfaceMapResultSchema,
  type AssessmentExecution,
  type AssessmentHistory,
  type AssessmentReport,
  type AssessmentSummary,
  type AssessmentView,
  type EvidenceComment,
  type EvidenceImage,
  type PackagePreview,
  type PackageResult,
  type LiveFrame,
  type PlanDocument,
  type PlanProposal,
  type PlanSubmission,
  type Publication,
  type PublicationTarget,
  type RegressionSuggestion,
  type AssessmentPlanVersion,
  type StoredPlan,
  type SurfaceMap
} from '@/shared/schema';

/** O que a pessoa escolhe ao criar a avaliação. O motor confere cada campo e recusa com o motivo. */
export interface EnvironmentRequest {
  kind: string;
  baseUrl: string;
  allowedOrigins: string[];
  readOnlyOrigins: string[];
  allowPrivateNetwork: boolean;
}

export async function listAssessments(client: EngineClient, projectId: string): Promise<AssessmentSummary[]> {
  return (await client.request('quality.assessment.list', { projectId }, assessmentListSchema)).assessments;
}

export function createAssessment(
  client: EngineClient,
  projectId: string,
  environment: EnvironmentRequest
): Promise<AssessmentView> {
  return client.request('quality.assessment.create', { projectId, environment }, assessmentViewSchema);
}

export function readAssessment(client: EngineClient, projectId: string, assessmentId: string): Promise<AssessmentView> {
  return client.request('quality.assessment.detail', { projectId, assessmentId }, assessmentViewSchema);
}

/** Confere o endereço de novo, pela mesma guarda de rede da criação. */
export function recheckAssessment(
  client: EngineClient,
  projectId: string,
  assessmentId: string
): Promise<AssessmentView> {
  return client.request('quality.assessment.check', { projectId, assessmentId }, assessmentViewSchema);
}

/** O usuário e a senha ficam só na memória do motor e nunca voltam numa resposta. */
export function setCredentials(
  client: EngineClient,
  projectId: string,
  assessmentId: string,
  username: string,
  password: string
): Promise<AssessmentView> {
  return client.request(
    'quality.assessment.credentials.set',
    { projectId, assessmentId, username, password },
    assessmentViewSchema
  );
}

export function discardCredentials(
  client: EngineClient,
  projectId: string,
  assessmentId: string
): Promise<AssessmentView> {
  return client.request('quality.assessment.credentials.discard', { projectId, assessmentId }, assessmentViewSchema);
}

/** Apaga a pasta inteira da avaliação: o registro e tudo o que as etapas guardaram nela. */
export async function removeAssessment(client: EngineClient, projectId: string, assessmentId: string): Promise<void> {
  await client.request('quality.assessment.remove', { projectId, assessmentId }, assessmentRemovedSchema);
}

/** O último mapa gravado; nulo quando ainda não foi lido. */
export async function readMap(
  client: EngineClient,
  projectId: string,
  assessmentId: string
): Promise<SurfaceMap | null> {
  return (await client.request('quality.assessment.map.get', { projectId, assessmentId }, surfaceMapResultSchema)).map;
}

/** Lê as rotas, telas e endpoints do código do projeto. Não abre a aplicação. */
export async function scanMap(
  client: EngineClient,
  projectId: string,
  assessmentId: string
): Promise<SurfaceMap | null> {
  return (await client.request('quality.assessment.map.scan', { projectId, assessmentId }, surfaceMapResultSchema)).map;
}

/** Abre a aplicação só por leitura e segue os links. Pode levar minutos: o motor para sozinho nos limites dele. */
export async function observeMap(
  client: EngineClient,
  projectId: string,
  assessmentId: string
): Promise<SurfaceMap | null> {
  return (await client.request('quality.assessment.map.observe', { projectId, assessmentId }, surfaceMapResultSchema))
    .map;
}

/**
 * O que rodar de novo e o que mudou sem cenário, pelo diff do projeto. Sem base, são as alterações locais; com uma base (branch, tag ou
 * commit), a comparação com ela. Só leitura: o motor lê o git e o mapa gravado e não executa nada.
 */
export async function readRegression(
  client: EngineClient,
  projectId: string,
  assessmentId: string,
  baseRef: string
): Promise<RegressionSuggestion> {
  const base = baseRef.trim();
  return (
    await client.request(
      'quality.assessment.regression',
      { projectId, assessmentId, ...(base ? { baseRef: base } : {}) },
      regressionResultSchema
    )
  ).regression;
}

// ---- o plano e a execução ----

/** O plano que o motor guardou, com a impressão que a aprovação vale (nulo quando ainda não há plano), e as versões já aprovadas. */
export async function readPlan(
  client: EngineClient,
  projectId: string,
  assessmentId: string
): Promise<{ plan: StoredPlan | null; versions: AssessmentPlanVersion[] }> {
  return client.request('quality.assessment.plan.get', { projectId, assessmentId }, planResultSchema);
}

/** O plano que o agente da sessão gravou no projeto. Só leitura: nada é guardado nem executado. */
export async function readProposal(client: EngineClient, projectId: string): Promise<PlanProposal | null> {
  return (await client.request('quality.assessment.plan.proposal', { projectId }, planProposalResultSchema)).proposal;
}

/** Um plano que o motor recusa volta com todos os problemas, e não como erro: quem editou precisa vê-los de uma vez. */
export function savePlan(
  client: EngineClient,
  projectId: string,
  assessmentId: string,
  plan: PlanDocument
): Promise<PlanSubmission> {
  return client.request('quality.assessment.plan.set', { projectId, assessmentId, plan }, planSubmissionSchema);
}

/** Só roda o plano cuja impressão é a aprovada; um plano que mudou depois da aprovação o motor recusa. */
export async function startRun(
  client: EngineClient,
  projectId: string,
  assessmentId: string,
  planHash: string,
  confirmedScenarios: string[],
  data?: { planHash: string; acceptShared: boolean } | null,
  /** Acompanhar a página enquanto o plano roda: o motor guarda os últimos quadros na memória, e só lá. */
  liveView = false,
  /** Um tamanho de janela do navegador (`BROWSER_VIEWPORTS`); sem ele, vale o padrão do motor. */
  viewport?: string | null
): Promise<string> {
  // A aprovação do plano de dados vai separada: outra impressão, outra decisão da pessoa. Sem plano de dados, o pedido é o de sempre.
  const params = data
    ? {
        projectId,
        assessmentId,
        planHash,
        confirmedScenarios,
        dataPlanHash: data.planHash,
        acceptSharedData: data.acceptShared
      }
    : { projectId, assessmentId, planHash, confirmedScenarios };
  return (
    await client.request(
      'quality.assessment.run',
      { ...params, ...(liveView ? { liveView: true } : {}), ...(viewport ? { viewport } : {}) },
      assessmentRunStartedSchema
    )
  ).runId;
}

/**
 * Sem `afterSeq`, o quadro mais novo; com ele, o próximo que ainda não se tem (os quadros saem na ordem, sem pular um), ou nulo.
 * Só a memória do motor: nada vem do disco.
 */
export async function readFrame(
  client: EngineClient,
  projectId: string,
  assessmentId: string,
  afterSeq: number | null
): Promise<LiveFrame | null> {
  const params = afterSeq === null ? { projectId, assessmentId } : { projectId, assessmentId, afterSeq };
  return (await client.request('quality.assessment.frame', params, frameResultSchema)).frame;
}

/** A imagem de uma evidência, pelo caminho que o resultado registrou. O motor só entrega o que o resultado aponta e que confere com o hash. */
export function readEvidenceImage(
  client: EngineClient,
  projectId: string,
  assessmentId: string,
  file: string
): Promise<EvidenceImage> {
  return client.request('quality.assessment.evidence.image', { projectId, assessmentId, file }, evidenceImageSchema);
}

export async function readEvidenceComments(
  client: EngineClient,
  projectId: string,
  assessmentId: string
): Promise<EvidenceComment[]> {
  return (
    await client.request(
      'quality.assessment.evidence.comments',
      { projectId, assessmentId },
      evidenceCommentsResultSchema
    )
  ).comments;
}

/** Grava, troca ou (com texto vazio) tira o comentário de um passo. Devolve todos os comentários da execução e se o motor cobriu algum segredo. */
export function saveEvidenceComment(
  client: EngineClient,
  projectId: string,
  assessmentId: string,
  scenarioId: string,
  stepIndex: number,
  text: string
): Promise<{ comments: EvidenceComment[]; redacted: boolean }> {
  return client.request(
    'quality.assessment.evidence.comment.set',
    { projectId, assessmentId, scenarioId, stepIndex, text },
    evidenceCommentSetResultSchema
  );
}

/** O que iria no pacote, e para onde. Não grava nada. */
export async function previewPackage(
  client: EngineClient,
  projectId: string,
  assessmentId: string
): Promise<PackagePreview> {
  return (
    await client.request('quality.assessment.package.preview', { projectId, assessmentId }, packagePreviewResultSchema)
  ).package;
}

/** Grava o zip na pasta Downloads. Num ambiente que não é local, o motor só grava com o aviso confirmado. */
export async function exportPackage(
  client: EngineClient,
  projectId: string,
  assessmentId: string,
  acknowledgeNonLocal: boolean
): Promise<PackageResult> {
  return (
    await client.request(
      'quality.assessment.package.export',
      { projectId, assessmentId, acknowledgeNonLocal },
      packageExportResultSchema
    )
  ).package;
}

export interface ExecutionReading {
  execution: AssessmentExecution | null;
  /** A pessoa pausou a execução em curso. */
  paused: boolean;
}

export async function readExecution(
  client: EngineClient,
  projectId: string,
  assessmentId: string
): Promise<ExecutionReading> {
  return client.request('quality.assessment.execution', { projectId, assessmentId }, executionResultSchema);
}

/** Pausa ou retoma a execução em curso. O passo que roda termina; o seguinte espera, e o tempo parado não conta nos prazos. */
export async function setRunPaused(
  client: EngineClient,
  projectId: string,
  assessmentId: string,
  paused: boolean
): Promise<boolean> {
  return (await client.request('quality.assessment.pause', { projectId, assessmentId, paused }, pauseResultSchema))
    .paused;
}

/** O relatório da última execução, lido do que está gravado; nulo até a execução terminar. Não traz segredo. */
export async function readReport(
  client: EngineClient,
  projectId: string,
  assessmentId: string
): Promise<AssessmentReport | null> {
  return (await client.request('quality.assessment.report', { projectId, assessmentId }, reportResultSchema)).report;
}

/** As avaliações do projeto com o resultado da última execução de cada uma e as contagens que saem desses registros. */
export async function readHistory(client: EngineClient, projectId: string): Promise<AssessmentHistory> {
  return (await client.request('quality.assessment.history', { projectId }, historyResultSchema)).history;
}

export async function stopRun(client: EngineClient, runId: string): Promise<void> {
  await client.request('run.cancel', { runId }, cancelSchema);
}

/** O que a pessoa escolheu publicar. O motor confere cada campo e recusa com o motivo; nada sai por este pedido. */
export interface PublicationRequest {
  integrationId: string;
  taskKey: string;
  summary: boolean;
  defectScenarioIds: string[];
  issueType: string;
  imageFiles: string[];
}

/** Os Jira do projeto onde se pode publicar, e os que não deixam, com o motivo. Só lê o que está gravado aqui. */
export async function listPublicationTargets(client: EngineClient, projectId: string): Promise<PublicationTarget[]> {
  return (await client.request('quality.publication.targets', { projectId }, publicationTargetsResultSchema)).targets;
}

/** Monta a prévia exata do que iria ao Jira e a grava. O Jira não é chamado. */
export async function previewPublication(
  client: EngineClient,
  projectId: string,
  assessmentId: string,
  request: PublicationRequest
): Promise<Publication> {
  return (
    await client.request(
      'quality.publication.preview',
      { projectId, assessmentId, ...request },
      publicationResultEnvelopeSchema
    )
  ).publication;
}

/** O único pedido que envia. Leva a impressão da prévia que a pessoa viu: se o resultado mudou desde então, o motor não envia. */
export async function confirmPublication(
  client: EngineClient,
  projectId: string,
  assessmentId: string,
  publication: Publication
): Promise<Publication> {
  return (
    await client.request(
      'quality.publication.confirm',
      { projectId, assessmentId, publicationId: publication.id, previewHash: publication.previewHash, confirm: true },
      publicationResultEnvelopeSchema
    )
  ).publication;
}

export async function listPublications(
  client: EngineClient,
  projectId: string,
  assessmentId: string
): Promise<Publication[]> {
  return (await client.request('quality.publication.list', { projectId, assessmentId }, publicationListResultSchema))
    .publications;
}
