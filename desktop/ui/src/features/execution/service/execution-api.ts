import { createIntegrationApi } from '@/features/integrations';
import { runUntilDone, type EngineClient } from '@/shared/api';
import {
  permissionRuleAddResultSchema,
  projectHarnessResultSchema,
  projectTaskDeliverySchema,
  runDetailSchema,
  runStartedSchema,
  taskEnvironmentResultSchema,
  type ProjectHarness,
  type ProjectTaskDelivery,
  type TaskEnvironment
} from '@/shared/schema';

/** O ambiente da tarefa, se já foi preparado. Só lê: quem cria é `prepareTaskEnvironment`, a pedido da pessoa. */
export async function readTaskEnvironment(
  client: EngineClient,
  projectId: string,
  branch: string
): Promise<TaskEnvironment> {
  return (await client.request('taskenv.status', { projectId, branch }, taskEnvironmentResultSchema)).environment;
}

/** O harness que o projeto já tem (instruções, skills, agentes, gates). Só lê a pasta do projeto. */
export async function readProjectHarness(client: EngineClient, projectId: string): Promise<ProjectHarness> {
  return (await client.request('taskenv.harness', { projectId }, projectHarnessResultSchema)).harness;
}

/** Cria a worktree da tarefa na pasta de dados do Spock; repetir devolve a mesma. `brief` é o pedido guardado ao lado dela. */
export async function prepareTaskEnvironment(
  client: EngineClient,
  projectId: string,
  branch: string,
  brief: string
): Promise<TaskEnvironment> {
  return (await client.request('taskenv.prepare', { projectId, branch, brief }, taskEnvironmentResultSchema))
    .environment;
}

/** O pull request da tarefa, procurado no que o Spock já sincronizou do GitHub. A chave só vale no formato do Jira (APP-123). */
export function readTaskDelivery(
  client: EngineClient,
  projectId: string,
  task: { key: string | null; branch: string }
): Promise<ProjectTaskDelivery> {
  return client.request(
    'management.taskdelivery',
    { projectId, branch: task.branch, ...(task.key ? { key: task.key } : {}) },
    projectTaskDeliverySchema
  );
}

/**
 * Sincroniza as fontes com pull requests do projeto e lê de novo. O PR que o agente acabou de abrir só aparece depois da
 * sincronização; uma fonte que falha não impede a leitura do que já estava guardado.
 */
export async function syncAndReadTaskDelivery(
  client: EngineClient,
  projectId: string,
  task: { key: string | null; branch: string }
): Promise<ProjectTaskDelivery> {
  const integrations = createIntegrationApi(client);
  const links = await integrations.integrations(projectId).catch(() => []);
  await Promise.allSettled(
    links
      .filter((link) => link.scope.dataKinds.includes('pullRequests'))
      .map((link) => integrations.sync(projectId, link.id))
  );
  return readTaskDelivery(client, projectId, task);
}

export type ResumeDecision = { approvalId: string; actionIds: string[] };

/** Só vale com a aprovação aberta aqui e agora: o motor confere a execução, o identificador e o tipo da ação. */
export async function addAlwaysAllowRule(
  client: EngineClient,
  projectId: string,
  runId: string,
  approvalId: string,
  kind: string
): Promise<void> {
  await client.request('permission.rule.add', { projectId, runId, approvalId, kind }, permissionRuleAddResultSchema);
}

/** Ações só são executadas se vierem aqui, com o `approvalId` da aprovação que o motor abriu. */
export function resumeWorkflow(
  client: EngineClient,
  projectId: string,
  runId: string,
  decision?: ResumeDecision
): Promise<{ runId: string }> {
  return client.request(
    'workflow.resume',
    decision && decision.actionIds.length > 0 ? { projectId, runId, ...decision } : { projectId, runId },
    runStartedSchema
  );
}

/** O que o diário diz sobre desfazer esta execução; o motor decide, a tela só mostra. */
export async function readUndoState(
  client: EngineClient,
  projectId: string,
  runId: string
): Promise<{ canRevert: boolean; reverted: boolean }> {
  const detail = await client.request('run.detail', { projectId, runId }, runDetailSchema);
  return { canRevert: detail.canRevert, reverted: detail.reverted };
}

/** Mesmo caminho do Harness: o arquivo só sai se ainda estiver como a ação o deixou. */
export async function revertRun(client: EngineClient, projectId: string, runId: string): Promise<void> {
  await runUntilDone(
    client,
    async () => (await client.request('harness.revert', { projectId, runId }, runStartedSchema)).runId
  );
}
