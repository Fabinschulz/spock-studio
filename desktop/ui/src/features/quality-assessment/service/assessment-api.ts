import type { EngineClient } from '@/shared/api';
import {
  assessmentListSchema,
  assessmentRemovedSchema,
  assessmentViewSchema,
  surfaceMapResultSchema,
  type AssessmentSummary,
  type AssessmentView,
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
