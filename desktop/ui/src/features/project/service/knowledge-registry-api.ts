import type { EngineClient } from '@/shared/api';
import {
  contextDeliveryEffectSchema,
  contextDeliveryListSchema,
  knowledgeRegistryEntrySchema,
  knowledgeRegistryListSchema,
  repositoryImportSchema,
  repositoryPlanSchema,
  repositoryStatusSchema,
  repositoryUnpublishSchema,
  sharedCheckSchema,
  sharedConsumptionSchema,
  sharedEntryResultSchema,
  sharedListSchema,
  type ContextDelivery,
  type ContextDeliveryEffect,
  type KnowledgeEntry,
  type KnowledgeView,
  type RepositoryImport,
  type RepositoryPlan,
  type RepositoryStatus,
  type SharedConsumption,
  type SharedEntry,
  type SharedFinding,
  type SharedView
} from '@/shared/schema';

export type SharedDraft = {
  title: string;
  whatIs: string;
  problem: string;
  whenToUse: string;
  whenToAvoid: string;
  technologies: string[];
};

export async function readRegistry(client: EngineClient, projectId: string): Promise<KnowledgeView[]> {
  const { entries } = await client.request('knowledge.registry.list', { projectId }, knowledgeRegistryListSchema);
  return entries;
}

/** O texto e a nota são os que a pessoa deixou na tela; `supersedes` só quando há conflito a resolver. */
export async function approveKnowledge(
  client: EngineClient,
  projectId: string,
  entryId: string,
  decision: { text: string; note: string; supersedes: string | null }
): Promise<KnowledgeEntry> {
  const params: Record<string, unknown> = { projectId, entryId, text: decision.text };
  if (decision.note.trim()) params.note = decision.note.trim();
  if (decision.supersedes) params.supersedes = decision.supersedes;
  const { entry } = await client.request('knowledge.registry.approve', params, knowledgeRegistryEntrySchema);
  return entry;
}

export async function rejectKnowledge(
  client: EngineClient,
  projectId: string,
  entryId: string,
  note: string
): Promise<KnowledgeEntry> {
  const { entry } = await client.request(
    'knowledge.registry.reject',
    { projectId, entryId, ...(note.trim() ? { note: note.trim() } : {}) },
    knowledgeRegistryEntrySchema
  );
  return entry;
}

export async function invalidateKnowledge(
  client: EngineClient,
  projectId: string,
  entryId: string,
  note: string
): Promise<KnowledgeEntry> {
  const { entry } = await client.request(
    'knowledge.registry.invalidate',
    { projectId, entryId, ...(note.trim() ? { note: note.trim() } : {}) },
    knowledgeRegistryEntrySchema
  );
  return entry;
}

/** As últimas entregas de contexto do projeto, da mais nova para a mais antiga; o registro não guarda o texto entregue. */
export async function readContextDeliveries(client: EngineClient, projectId: string): Promise<ContextDelivery[]> {
  const { deliveries } = await client.request(
    'context.deliveries.list',
    { projectId, limit: 20 },
    contextDeliveryListSchema
  );
  return deliveries;
}

/** Como terminaram as execuções que receberam contexto e as do mesmo tipo que não receberam: uma relação observada, não uma causa. */
export async function readContextEffect(client: EngineClient, projectId: string): Promise<ContextDeliveryEffect> {
  return client.request('context.deliveries.effect', { projectId }, contextDeliveryEffectSchema);
}

export async function readSharedLibrary(client: EngineClient): Promise<SharedView[]> {
  const { entries } = await client.request('knowledge.shared.list', {}, sharedListSchema);
  return entries;
}

/** A conferência sem gravar: roda a cada pedido da pessoa e devolve todos os achados de uma vez. */
export async function checkSharedDraft(
  client: EngineClient,
  projectId: string,
  entryId: string,
  draft: SharedDraft
): Promise<SharedFinding[]> {
  const { findings } = await client.request(
    'knowledge.shared.check',
    { projectId, entryId, ...draft },
    sharedCheckSchema
  );
  return findings;
}

export async function promoteKnowledge(
  client: EngineClient,
  projectId: string,
  entryId: string,
  draft: SharedDraft
): Promise<SharedEntry> {
  const { entry } = await client.request(
    'knowledge.shared.promote',
    { projectId, entryId, ...draft },
    sharedEntryResultSchema
  );
  return entry;
}

export async function demoteShared(client: EngineClient, entryId: string, note: string): Promise<SharedEntry> {
  const { entry } = await client.request(
    'knowledge.shared.demote',
    { entryId, ...(note.trim() ? { note: note.trim() } : {}) },
    sharedEntryResultSchema
  );
  return entry;
}

export async function readSharedConsumption(client: EngineClient, projectId: string): Promise<SharedConsumption> {
  const { consumption } = await client.request('knowledge.shared.consumption', { projectId }, sharedConsumptionSchema);
  return consumption;
}

export async function setSharedConsumption(
  client: EngineClient,
  projectId: string,
  enabled: boolean
): Promise<SharedConsumption> {
  const { consumption } = await client.request(
    'knowledge.shared.consume',
    { projectId, enabled },
    sharedConsumptionSchema
  );
  return consumption;
}

export async function readRepositoryStatus(client: EngineClient, projectId: string): Promise<RepositoryStatus> {
  const { repository } = await client.request('knowledge.registry.repository', { projectId }, repositoryStatusSchema);
  return repository;
}

/** O arquivo exato que iria para o repositório; nada é gravado. */
export async function planRepositoryFile(
  client: EngineClient,
  projectId: string,
  entryId: string
): Promise<RepositoryPlan> {
  const { plan } = await client.request(
    'knowledge.registry.publish.plan',
    { projectId, entryId },
    repositoryPlanSchema
  );
  return plan;
}

/** A gravação fica ligada ao hash do arquivo que a pessoa viu: se o texto mudou no meio, o motor recusa. */
export async function publishRepositoryFile(
  client: EngineClient,
  projectId: string,
  entryId: string,
  sha256: string
): Promise<RepositoryPlan> {
  const { plan } = await client.request(
    'knowledge.registry.publish',
    { projectId, entryId, sha256 },
    repositoryPlanSchema
  );
  return plan;
}

export async function unpublishRepositoryFile(
  client: EngineClient,
  projectId: string,
  entryId: string
): Promise<string> {
  const { path } = await client.request(
    'knowledge.registry.unpublish',
    { projectId, entryId },
    repositoryUnpublishSchema
  );
  return path;
}

/** Traz os arquivos novos da pasta como candidatos; nada vale até a pessoa aprovar. */
export async function importRepositoryFiles(client: EngineClient, projectId: string): Promise<RepositoryImport> {
  return client.request('knowledge.registry.import', { projectId }, repositoryImportSchema);
}

export type KnowledgeProposal = { kind: string; title: string; text: string; anchors: string[] };

/** A pessoa registra um candidato; ele só entra no contexto depois de aprovado. */
export async function proposeKnowledge(
  client: EngineClient,
  projectId: string,
  proposal: KnowledgeProposal
): Promise<KnowledgeEntry> {
  const { entry } = await client.request(
    'knowledge.registry.propose',
    { projectId, ...proposal },
    knowledgeRegistryEntrySchema
  );
  return entry;
}
