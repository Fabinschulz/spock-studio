import type { EngineClient } from '@/shared/api';
import {
  agentPolicySchema,
  contextFocusSchema,
  decisionListSchema,
  discoverySchema,
  harnessCatalogSchema,
  harnessRevisionsSchema,
  harnessStatusSchema,
  ideDiagnosticsResponseSchema,
  knowledgeGraphSchema,
  knowledgeMapSchema,
  knowledgeReachSchema,
  knowledgeRefreshSchema,
  knowledgeRefreshStatusSchema,
  knowledgeSearchSchema,
  knowledgeSeriesSchema,
  mcpInventorySchema,
  modernizationDestinationRecordSchema,
  modernizationDestinationSchema,
  modernizationPairCreateSchema,
  modernizationPairListSchema,
  modernizationPairRemoveSchema,
  modernizationParityDeclareSchema,
  modernizationParityObservationSchema,
  modernizationParityScenariosSchema,
  modernizationParitySchema,
  profileResultSchema,
  projectArchitectureSchema,
  projectKnowledgeSchema,
  projectModernizationSchema,
  runsSchema,
  type AgentPolicy,
  type ContextFocus,
  type DecisionSummary,
  type Discovery,
  type HarnessCatalog,
  type HarnessRevisions,
  type HarnessStatus,
  type IdeDiagnostics,
  type KnowledgeGraph,
  type KnowledgeMap,
  type KnowledgeReach,
  type KnowledgeRefresh,
  type KnowledgeRefreshStatus,
  type KnowledgeSearch,
  type KnowledgeSeries,
  type McpInventory,
  type ModernizationDestination,
  type ModernizationPair,
  type ModernizationPairList,
  type ModernizationParity,
  type ModernizationParityObservation,
  type ParityScenarioReview,
  type ParityVerdict,
  type ProjectArchitecture,
  type ProjectKnowledge,
  type ProjectModernization,
  type RunSummary,
  type ProfileResult
} from '@/shared/schema';

import type { AskRegion } from '../domain/brain/brain-ask';

export function readDiscovery(client: EngineClient, projectId: string): Promise<Discovery> {
  return client.request('project.discover', { projectId }, discoverySchema);
}

export async function readRuns(client: EngineClient, projectId: string): Promise<RunSummary[]> {
  const { runs } = await client.request('harness.runs', { projectId }, runsSchema);
  return runs;
}

export function readProfile(client: EngineClient, projectId: string): Promise<ProfileResult> {
  return client.request('engineering.profile', { projectId }, profileResultSchema);
}

export async function refreshProfile(client: EngineClient, projectId: string): Promise<ProfileResult> {
  const result = await client.request('engineering.analyze', { projectId }, profileResultSchema);
  if (!result.profile) throw new Error('O motor não devolveu o perfil.');
  return result;
}

/** O índice só é consultado se a inteligência local já estiver ligada. */
export function readKnowledge(client: EngineClient, projectId: string): Promise<ProjectKnowledge> {
  return client.request('engineering.knowledge', { projectId }, projectKnowledgeSchema);
}

/** O mapa para a cena: sem `module`, os módulos; com ele, os arquivos do módulo (`.` é a raiz). */
export function readKnowledgeGraph(client: EngineClient, projectId: string, module?: string): Promise<KnowledgeGraph> {
  return client.request(
    'engineering.knowledge.graph',
    module === undefined ? { projectId } : { projectId, module },
    knowledgeGraphSchema
  );
}

/** Commits por mês do projeto e dos módulos mais ativos, só contagens. Como o mapa, só lê o índice: com a inteligência local desligada responde `unavailable`. */
export function readKnowledgeSeries(client: EngineClient, projectId: string): Promise<KnowledgeSeries> {
  return client.request('engineering.knowledge.series', { projectId }, knowledgeSeriesSchema);
}

/**
 * Quem depende do arquivo, até `depth` saltos (de 1 a 6), com força, rota, evidência, corte e pontos cegos: a mesma travessia da `spock_impact`.
 * Como o mapa, só lê o índice: com a inteligência local desligada responde `unavailable`.
 */
export function readKnowledgeReach(
  client: EngineClient,
  projectId: string,
  path: string,
  depth: number
): Promise<KnowledgeReach> {
  return client.request('engineering.knowledge.reach', { projectId, target: path, depth }, knowledgeReachSchema);
}

/**
 * O texto que abre a pergunta sobre um arquivo, um módulo ou um conhecimento ancorado, montado pelo motor com o que o mapa sabe da região. Como o
 * impacto, só lê o índice: com a inteligência local desligada responde `unavailable`.
 */
export function readContextFocus(client: EngineClient, projectId: string, region: AskRegion): Promise<ContextFocus> {
  return client.request('context.focus', { projectId, kind: region.kind, target: region.target }, contextFocusSchema);
}

/** As decisões registradas do projeto, só o resumo: o mapa mostra título e texto, não os fatos do dia. */
export async function readDecisions(client: EngineClient, projectId: string): Promise<DecisionSummary[]> {
  const { decisions } = await client.request('decision.list', { projectId }, decisionListSchema);
  return decisions;
}

/**
 * Os melhores trechos do índice para o texto (até dez), sem o corpo. Sem `areas`, só arquivos do projeto, o que o mapa marca; com elas, também
 * as outras áreas pedidas (decisões, conhecimento aprovado...). Como o mapa, só lê: com a inteligência local desligada responde `unavailable`.
 */
export function searchKnowledge(
  client: EngineClient,
  projectId: string,
  query: string,
  areas?: readonly string[]
): Promise<KnowledgeSearch> {
  return client.request(
    'engineering.knowledge.search',
    areas && areas.length > 0 ? { projectId, query, areas } : { projectId, query },
    knowledgeSearchSchema
  );
}

/** Só lê o índice: com a inteligência local desligada, o motor responde `unavailable` sem ligá-la. */
export function readKnowledgeMap(client: EngineClient, projectId: string): Promise<KnowledgeMap> {
  return client.request('engineering.knowledge.map', { projectId }, knowledgeMapSchema);
}

/** Liga a inteligência local se algo mudou; com o projeto igual ao da última vez, responde sem abrir o índice. */
export function refreshKnowledge(client: EngineClient, projectId: string): Promise<KnowledgeRefresh> {
  return client.request('engineering.knowledge.refresh', { projectId }, knowledgeRefreshSchema);
}

/** Leve de propósito: a tela consulta a cada poucos segundos enquanto a atualização roda, e o motor não relê o projeto. */
export function readKnowledgeRefreshStatus(client: EngineClient, projectId: string): Promise<KnowledgeRefreshStatus> {
  return client.request('engineering.knowledge.refresh.status', { projectId }, knowledgeRefreshStatusSchema);
}

/** Lê o código de novo a cada chamada e confere a avaliação contra essa mesma análise; não chama modelo. */
export async function readArchitecture(client: EngineClient, projectId: string): Promise<ProjectArchitecture> {
  const { architecture } = await client.request('project.architecture', { projectId }, projectArchitectureSchema);
  return architecture;
}

/** O plano que o agente gravou, conferido contra a avaliação atual, com a decisão da pessoa em cada passo. */
export async function readModernization(client: EngineClient, projectId: string): Promise<ProjectModernization> {
  const { modernization } = await client.request('modernization.plan', { projectId }, projectModernizationSchema);
  return modernization;
}

/** Registra a decisão na memória de decisões do projeto; vale só para o texto atual do passo. */
export async function decideModernizationStep(
  client: EngineClient,
  projectId: string,
  stepId: string,
  decision: 'approved' | 'rejected',
  rationale: string
): Promise<ProjectModernization> {
  const { modernization } = await client.request(
    'modernization.decide',
    { projectId, stepId, decision, rationale: rationale.trim() || null },
    projectModernizationSchema
  );
  return modernization;
}
/** A decisão do destino que vale, as substituídas e o que o catálogo oferece para escolher. */
export async function readDestination(client: EngineClient, projectId: string): Promise<ModernizationDestination> {
  const { destination } = await client.request(
    'modernization.destination.get',
    { projectId },
    modernizationDestinationSchema
  );
  return destination;
}

export interface DestinationRecordRequest {
  versions: { technology: string; version: string }[];
  rationale: string;
  constraints: { database: string | null; hosting: string | null; pipeline: string | null };
  discarded: { option: string; reason: string }[];
  destinationProjectId: string | null;
}

/** Grava uma decisão nova, que substitui a atual; o suporte de cada linha é lido pelo motor no catálogo, não vai no pedido. */
export function recordDestination(client: EngineClient, projectId: string, request: DestinationRecordRequest) {
  return client.request(
    'modernization.destination.record',
    { projectId, ...request },
    modernizationDestinationRecordSchema
  );
}

/** Os pares de modernização e os projetos autorizados que podem entrar num par novo. */
export function listPairs(client: EngineClient): Promise<ModernizationPairList> {
  return client.request('modernization.pair.list', {}, modernizationPairListSchema);
}

/** Cria o par. Só a pessoa pede; os dois projetos precisam estar autorizados e não podem já formar um par. */
export async function createPair(
  client: EngineClient,
  legacyProjectId: string,
  modernProjectId: string
): Promise<ModernizationPair> {
  const { pair } = await client.request(
    'modernization.pair.create',
    { legacyProjectId, modernProjectId },
    modernizationPairCreateSchema
  );
  return pair;
}

/** Remove o par e apaga o espaço de comparação e as declarações dele. Só a pessoa pede. */
export async function removePair(client: EngineClient, pairId: string) {
  const { removal } = await client.request('modernization.pair.remove', { pairId }, modernizationPairRemoveSchema);
  return removal;
}

/** Os estados de paridade de um par, o relatório e as declarações guardadas. Só lê: os estados são recalculados a cada leitura. */
export function readParity(client: EngineClient, pairId: string, limit?: number): Promise<ModernizationParity> {
  return client.request('modernization.parity.get', { pairId, ...(limit ? { limit } : {}) }, modernizationParitySchema);
}

/** Calcula o casamento do par e devolve os estados. Grava só no arquivo do par; só a pessoa pede. */
export function computeParity(client: EngineClient, pairId: string, limit?: number): Promise<ModernizationParity> {
  return client.request(
    'modernization.parity.compute',
    { pairId, ...(limit ? { limit } : {}) },
    modernizationParitySchema
  );
}

export interface ParityDeclarationRequest {
  verdict: ParityVerdict;
  legacyCapabilityId: string;
  /** Só em confirmar e recusar, que são sobre um par de capacidades. */
  modernCapabilityId: string | null;
  /** Obrigatório em "substituído" e "não aplicável". */
  reason: string | null;
}

/** Grava uma declaração nova da pessoa; a anterior do mesmo assunto continua guardada e passa a apontar para esta. */
export function declareParity(client: EngineClient, pairId: string, request: ParityDeclarationRequest) {
  return client.request('modernization.parity.declare', { pairId, ...request }, modernizationParityDeclareSchema);
}

/** Os cenários de comportamento do par como a pessoa os lê antes de aprovar: os passos de cada lado e os avisos de cada par. Só lê. */
export async function readParityScenarios(client: EngineClient, pairId: string): Promise<ParityScenarioReview | null> {
  return (await client.request('modernization.parity.scenarios', { pairId }, modernizationParityScenariosSchema))
    .scenarios;
}

/** A observação que vale para o par, com o desfecho de cada cenário lido das duas execuções gravadas. Só lê. */
export function readParityObservation(client: EngineClient, pairId: string): Promise<ModernizationParityObservation> {
  return client.request('modernization.parity.observation', { pairId }, modernizationParityObservationSchema);
}

/** A aprovação do plano de dados de teste de um lado; nula quando a avaliação daquele lado não tem plano de dados. */
export type ParitySideDataApproval = { planHash: string; acceptShared: boolean } | null;

export interface ParityObserveRequest {
  /** A impressão dos cenários que a pessoa leu: se o arquivo mudou depois, o motor não executa. */
  scenariosHash: string;
  legacyAssessmentId: string;
  modernAssessmentId: string;
  confirmedScenarios: string[];
  legacyData: ParitySideDataApproval;
  modernData: ParitySideDataApproval;
}

const sideData = (role: 'legacy' | 'modern', data: ParitySideDataApproval) =>
  data ? { [`${role}DataPlanHash`]: data.planHash, [`${role}AcceptSharedData`]: data.acceptShared } : {};

/** Manda executar os cenários nos dois lados. Só a pessoa pede; a aprovação dos dados de cada lado vai separada, como na avaliação do sistema. */
export function observeParity(
  client: EngineClient,
  pairId: string,
  { legacyData, modernData, ...request }: ParityObserveRequest
): Promise<ModernizationParityObservation> {
  return client.request(
    'modernization.parity.observe',
    { pairId, ...request, ...sideData('legacy', legacyData), ...sideData('modern', modernData) },
    modernizationParityObservationSchema
  );
}

export function readHarness(client: EngineClient, projectId: string): Promise<HarnessStatus> {
  return client.request('engineering.harness', { projectId }, harnessStatusSchema);
}

export function readPolicy(client: EngineClient): Promise<AgentPolicy> {
  return client.request('engineering.policy', {}, agentPolicySchema);
}

export function readMcp(client: EngineClient, projectId: string): Promise<McpInventory> {
  return client.request('engineering.mcp', { projectId }, mcpInventorySchema);
}

/** O que cada ferramenta de IA fez com o Spock neste projeto, lido do registro de auditoria. */
export async function readIdeDiagnostics(client: EngineClient, projectId: string): Promise<IdeDiagnostics> {
  const { diagnostics } = await client.request('ide.diagnostics', { projectId }, ideDiagnosticsResponseSchema);
  return diagnostics;
}

export function readCatalog(client: EngineClient, projectId: string | null): Promise<HarnessCatalog> {
  return client.request('engineering.catalog', projectId === null ? {} : { projectId }, harnessCatalogSchema);
}

export function readRevisions(client: EngineClient, projectId: string): Promise<HarnessRevisions> {
  return client.request('engineering.revisions', { projectId }, harnessRevisionsSchema);
}
