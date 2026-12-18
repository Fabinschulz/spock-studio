import { createIntegrationApi } from '@/features/integrations';
import { runUntilDone, type EngineClient } from '@/shared/api';
import {
  agentActivityResultSchema,
  executionIntelligenceResultSchema,
  permissionRuleAddResultSchema,
  projectHarnessResultSchema,
  projectTaskDeliverySchema,
  runDetailSchema,
  runStartedSchema,
  taskContextSchema,
  taskEnvironmentResultSchema,
  type AgentActivity,
  type ExecutionIntelligence,
  type ProjectHarness,
  type ProjectTaskDelivery,
  type TaskContext,
  type TaskEnvironment
} from '@/shared/schema';

/** O ambiente da tarefa, se já foi preparado. Só lê: quem cria é a preparação do projeto (`repo.prepare`), a pedido da pessoa. */
export async function readTaskEnvironment(
  client: EngineClient,
  projectId: string,
  branch: string
): Promise<TaskEnvironment> {
  return (await client.request('taskenv.status', { projectId, branch }, taskEnvironmentResultSchema)).environment;
}

/**
 * O que o motor sabe do agente que trabalha na tarefa, mesmo rodando fora do aplicativo: o git da worktree, o PR da branch e o que o agente avisou
 * (`spock_task_progress`). Só lê.
 */
export async function readTaskAgent(client: EngineClient, projectId: string, branch: string): Promise<AgentActivity> {
  return (await client.request('taskenv.agent', { projectId, branch }, agentActivityResultSchema)).agent;
}

/** O harness que o projeto já tem (instruções, skills, agentes, gates). Só lê a pasta do projeto. */
export async function readProjectHarness(client: EngineClient, projectId: string): Promise<ProjectHarness> {
  return (await client.request('taskenv.harness', { projectId }, projectHarnessResultSchema)).harness;
}

/**
 * A inteligência que nasceu na tarefa (conhecimento, decisões, arquitetura, skills, regras e agentes fora do lock do Spock), lida do git da
 * worktree. Só lê: o Spock não commita nada por causa dela.
 */
export async function readExecutionIntelligence(
  client: EngineClient,
  projectId: string,
  branch: string
): Promise<ExecutionIntelligence> {
  return (await client.request('taskenv.intelligence', { projectId, branch }, executionIntelligenceResultSchema))
    .intelligence;
}

/**
 * O recorte do projeto para a tarefa (evidências do índice, quem usa e testa os arquivos delas), que vai dentro do pedido ao agente. O motor o registra
 * como entrega de contexto, com a execução e a chave da tarefa. Sem modelo.
 */
export function readTaskContext(
  client: EngineClient,
  params: { projectId: string; runId: string; taskKey: string | null; goal: string }
): Promise<TaskContext> {
  const { projectId, runId, taskKey, goal } = params;
  return client.request(
    'context.taskContext',
    { projectId, runId, goal, ...(taskKey ? { taskKey } : {}) },
    taskContextSchema
  );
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

const SYNC_POLL_MS = 1500;
const SYNC_MAX_WAIT_MS = 60_000;
const RECENT_READ_MS = 2 * 60_000;

/** Espera as sincronizações pedidas terminarem, até um limite: o que não terminou a tempo fica para a próxima leitura. */
async function waitForSyncs(
  integrations: ReturnType<typeof createIntegrationApi>,
  projectId: string,
  ids: ReadonlySet<string>
): Promise<void> {
  const deadline = Date.now() + SYNC_MAX_WAIT_MS;
  while (Date.now() < deadline) {
    const links = await integrations.integrations(projectId).catch(() => []);
    if (!links.some((link) => ids.has(link.id) && link.syncing)) return;
    await new Promise((resolve) => setTimeout(resolve, SYNC_POLL_MS));
  }
}

/**
 * Sincroniza as fontes com pull requests do projeto, espera terminar e lê de novo. O PR que o agente acabou de abrir só
 * aparece depois da sincronização, que o motor roda em segundo plano: ler logo após pedir perderia o PR recém-aberto. Uma
 * fonte que falha não impede a leitura do que já estava guardado.
 */
export async function syncAndReadTaskDelivery(
  client: EngineClient,
  projectId: string,
  task: { key: string | null; branch: string }
): Promise<ProjectTaskDelivery> {
  const integrations = createIntegrationApi(client);
  const links = await integrations.integrations(projectId).catch(() => []);
  const sources = links.filter((link) => link.scope.dataKinds.includes('pullRequests'));
  await Promise.allSettled(sources.map((link) => integrations.sync(projectId, link.id)));
  await waitForSyncs(integrations, projectId, new Set(sources.map((link) => link.id)));
  return readTaskDelivery(client, projectId, task);
}

/**
 * Depois da entrega (a tarefa feita e o PR aberto) o Jira costuma ter mudado de estado; sincronizar as fontes de tarefas faz
 * a lista do Início já abrir atual. Só pede e não espera: quem abrir a lista no meio encontra a sincronização em curso e a
 * aguarda. Qualquer falha é engolida, porque a lista se atualiza sozinha ao abrir quando a leitura está velha.
 */
export async function refreshTaskSources(client: EngineClient, projectId: string): Promise<void> {
  const integrations = createIntegrationApi(client);
  const links = await integrations.integrations(projectId).catch(() => []);
  const now = Date.now();
  // Uma fonte lida há instantes (a do próprio pedido de "Procurar o PR", por exemplo) já traz o estado novo.
  const justRead = (at: string | null) => at !== null && now - Date.parse(at) < RECENT_READ_MS;
  const sources = links.filter(
    (link) =>
      link.scope.dataKinds.includes('issues') &&
      link.connectionStatus === 'connected' &&
      !link.syncing &&
      !justRead(link.items.lastSyncedAt)
  );
  await Promise.allSettled(sources.map((link) => integrations.sync(projectId, link.id)));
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
