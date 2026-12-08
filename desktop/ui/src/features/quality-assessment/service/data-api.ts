import type { EngineClient } from '@/shared/api';
import {
  dataPlanSubmissionSchema,
  dataSchemaResultSchema,
  dataViewResultSchema,
  databaseListSchema,
  type DatabaseView,
  type DataPlanSubmission,
  type TestDataSchema,
  type TestDataView
} from '@/shared/schema';

/** Os dados de teste da avaliação: o banco marcado, a credencial de escrita (só o estado), o plano de dados e o inventário. */
export async function readData(client: EngineClient, projectId: string, assessmentId: string): Promise<TestDataView> {
  return (await client.request('quality.assessment.data.get', { projectId, assessmentId }, dataViewResultSchema)).data;
}

/** As conexões de banco do projeto: a pessoa escolhe entre elas qual é de teste. A senha de leitura nunca sai do motor. */
export async function readConnections(client: EngineClient, projectId: string): Promise<DatabaseView[]> {
  return (await client.request('database.list', { projectId }, databaseListSchema)).overview.databases;
}

export interface TargetRequest {
  connectionId: string;
  isolation: string;
  note: string;
}

/** Marcar um banco como de teste é uma decisão da pessoa: o motor não escreve em nenhum outro. */
export async function markTarget(
  client: EngineClient,
  projectId: string,
  assessmentId: string,
  target: TargetRequest
): Promise<TestDataView> {
  return (
    await client.request(
      'quality.assessment.data.target.set',
      {
        projectId,
        assessmentId,
        connectionId: target.connectionId,
        markedAsTest: true,
        isolation: target.isolation,
        note: target.note.trim() === '' ? null : target.note.trim()
      },
      dataViewResultSchema
    )
  ).data;
}

export async function unmarkTarget(
  client: EngineClient,
  projectId: string,
  assessmentId: string
): Promise<TestDataView> {
  return (
    await client.request('quality.assessment.data.target.clear', { projectId, assessmentId }, dataViewResultSchema)
  ).data;
}

/** O usuário e a senha de escrita ficam só na memória do motor e nunca voltam numa resposta. */
export async function setWriteCredentials(
  client: EngineClient,
  projectId: string,
  assessmentId: string,
  username: string,
  password: string
): Promise<TestDataView> {
  return (
    await client.request(
      'quality.assessment.data.credentials.set',
      { projectId, assessmentId, username, password },
      dataViewResultSchema
    )
  ).data;
}

export async function discardWriteCredentials(
  client: EngineClient,
  projectId: string,
  assessmentId: string
): Promise<TestDataView> {
  return (
    await client.request(
      'quality.assessment.data.credentials.discard',
      { projectId, assessmentId },
      dataViewResultSchema
    )
  ).data;
}

/** As tabelas e colunas do banco de teste, lidas do próprio banco, para a pessoa montar o plano com os nomes certos. */
export async function readTestSchema(
  client: EngineClient,
  projectId: string,
  assessmentId: string
): Promise<TestDataSchema> {
  return (await client.request('quality.assessment.data.schema', { projectId, assessmentId }, dataSchemaResultSchema))
    .schema;
}

/** Um plano de dados que o motor recusa volta com todos os problemas, e não como erro. */
export function saveDataPlan(
  client: EngineClient,
  projectId: string,
  assessmentId: string,
  plan: unknown
): Promise<DataPlanSubmission> {
  return client.request(
    'quality.assessment.data.plan.set',
    { projectId, assessmentId, plan },
    dataPlanSubmissionSchema
  );
}

export async function clearDataPlan(
  client: EngineClient,
  projectId: string,
  assessmentId: string
): Promise<TestDataView> {
  return (await client.request('quality.assessment.data.plan.clear', { projectId, assessmentId }, dataViewResultSchema))
    .data;
}

/** Apaga só as linhas do inventário. Num banco de rede pede a credencial de escrita de novo se ela já saiu da memória. */
export async function cleanUp(client: EngineClient, projectId: string, assessmentId: string): Promise<TestDataView> {
  return (await client.request('quality.assessment.data.cleanup', { projectId, assessmentId }, dataViewResultSchema))
    .data;
}
