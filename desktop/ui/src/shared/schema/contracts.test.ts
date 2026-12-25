import agentResultFixture from '@contracts/fixtures/agents/run-result.json';
import aiToolsFixture from '@contracts/fixtures/aitools/list.json';
import autoGrantedFixture from '@contracts/fixtures/ai/valid/approval.auto_granted.data--uma-regra.json';
import auditFixture from '@contracts/fixtures/audit/audit.json';
import bootAnsweredFixture from '@contracts/fixtures/boot/start-answered.json';
import bootCapabilitiesFixture from '@contracts/fixtures/boot/capabilities.json';
import bootClarifyFixture from '@contracts/fixtures/boot/start-clarify.json';
import bootHandoffFixture from '@contracts/fixtures/boot/start-handoff.json';
import bootListFixture from '@contracts/fixtures/boot/list.json';
import bootProjectFixture from '@contracts/fixtures/boot/project.json';
import cloudCatalogFixture from '@contracts/fixtures/cloud/catalog.json';
import cloudConnectionsFixture from '@contracts/fixtures/cloud/connections.json';
import cloudLinksFixture from '@contracts/fixtures/cloud/links.json';
import cloudLoginCompletedFixture from '@contracts/fixtures/cloud/login-completed.json';
import cloudLoginFailedFixture from '@contracts/fixtures/cloud/login-failed.json';
import cloudLoginPromptFixture from '@contracts/fixtures/cloud/login-prompt.json';
import cloudLoginFixture from '@contracts/fixtures/cloud/login.json';
import cloudReadFixture from '@contracts/fixtures/cloud/read.json';
import iacLayoutFixture from '@contracts/fixtures/iac/layout.json';
import iacOfferFixture from '@contracts/fixtures/iac/offer.json';
import iacArchitectDraftFixture from '@contracts/fixtures/iac/architect-draft.json';
import iacArchitectProposalFixture from '@contracts/fixtures/iac/architect-proposal.json';
import iacBootstrapFixture from '@contracts/fixtures/iac/bootstrap-plan.json';
import iacCostEstimateFixture from '@contracts/fixtures/iac/cost-estimate.json';
import iacDriftFixture from '@contracts/fixtures/iac/drift-operation.json';
import iacDriftScheduleFixture from '@contracts/fixtures/iac/drift-schedule.json';
import iacGenerateOptionsFixture from '@contracts/fixtures/iac/generate-options.json';
import iacGeneratePlanFixture from '@contracts/fixtures/iac/generate-plan.json';
import iacOperationsFixture from '@contracts/fixtures/iac/operations.json';
import iacPlanCostFixture from '@contracts/fixtures/iac/plan-cost.json';
import iacStateResourcesFixture from '@contracts/fixtures/iac/state-resources.json';
import iacStateFixture from '@contracts/fixtures/iac/state.json';
import iacStatusFixture from '@contracts/fixtures/iac/status.json';
import contextReviewFixture from '@contracts/fixtures/context/review.json';
import ideConnectionFixture from '@contracts/fixtures/ide/connection.json';
import ideDiagnosticsGolden from '@contracts/fixtures/golden/ide-diagnostics.json';
import contextTaskGolden from '@contracts/fixtures/golden/context-task-context.json';
import contextFocusGolden from '@contracts/fixtures/golden/context-focus.json';
import ideaDraftFixture from '@contracts/fixtures/idea/draft.json';
import scaffoldFixture from '@contracts/fixtures/engineering/scaffold.json';
import ideaDesignFixture from '@contracts/fixtures/idea/design.json';
import ideaPlanFixture from '@contracts/fixtures/idea/plan.json';
import investigationFixture from '@contracts/fixtures/management/investigation.json';
import portfolioAnswerFixture from '@contracts/fixtures/management/portfolio-answer.json';
import portfolioEvidenceFixture from '@contracts/fixtures/management/portfolio-evidence.json';
import routineListFixture from '@contracts/fixtures/routines/list.json';
import securityPlanFixture from '@contracts/fixtures/security/plan.json';
import securityScanFixture from '@contracts/fixtures/security/scan.json';
import timelineFixture from '@contracts/fixtures/timeline/timeline.json';
import tracesFixture from '@contracts/fixtures/timeline/traces.json';
import { describe, expect, it } from 'vitest';

import applyFailure from '@contracts/fixtures/golden/apply-failure.json';
import engineeringCatalog from '@contracts/fixtures/engineering/catalog.json';
import engineeringHarness from '@contracts/fixtures/engineering/harness.json';
import engineeringKnowledgeExternal from '@contracts/fixtures/engineering/knowledge-external.json';
import engineeringMcp from '@contracts/fixtures/engineering/mcp.json';
import engineeringPolicy from '@contracts/fixtures/engineering/policy.json';
import engineeringKnowledge from '@contracts/fixtures/engineering/knowledge.json';
import engineeringKnowledgeGraphModule from '@contracts/fixtures/engineering/knowledge-graph-module.json';
import engineeringKnowledgeGraphOverview from '@contracts/fixtures/engineering/knowledge-graph-overview.json';
import engineeringKnowledgeSearch from '@contracts/fixtures/engineering/knowledge-search.json';
import engineeringKnowledgeSearchAreas from '@contracts/fixtures/engineering/knowledge-search-areas.json';
import engineeringKnowledgeReach from '@contracts/fixtures/engineering/knowledge-reach.json';
import engineeringKnowledgeSeries from '@contracts/fixtures/engineering/knowledge-series.json';
import engineeringKnowledgeMap from '@contracts/fixtures/engineering/knowledge-map.json';
import engineeringKnowledgeRefreshStatus from '@contracts/fixtures/engineering/knowledge-refresh-status.json';
import engineeringKnowledgeRefresh from '@contracts/fixtures/engineering/knowledge-refresh.json';
import contextDeliveriesEffect from '@contracts/fixtures/engineering/context-deliveries-effect.json';
import contextDeliveriesEffectBreakdown from '@contracts/fixtures/engineering/context-deliveries-effect-breakdown.json';
import contextDeliveriesList from '@contracts/fixtures/engineering/context-deliveries-list.json';
import contextDelivery from '@contracts/fixtures/engineering/context-delivery.json';
import searchEvalsDataset from '@contracts/fixtures/engineering/search-evals-dataset.json';
import searchEvalsDatasetInvalid from '@contracts/fixtures/engineering/search-evals-dataset-invalid.json';
import searchEvalsDatasetMissing from '@contracts/fixtures/engineering/search-evals-dataset-missing.json';
import searchEvalsRun from '@contracts/fixtures/engineering/search-evals-run.json';
import searchEvalsRunsList from '@contracts/fixtures/engineering/search-evals-runs-list.json';
import searchExecutionFixture from '@contracts/fixtures/engineering/search-execution.json';
import searchExecutionWithheld from '@contracts/fixtures/engineering/search-execution-withheld.json';
import searchExecutionsList from '@contracts/fixtures/engineering/search-executions-list.json';
import searchExecutionsSummary from '@contracts/fixtures/engineering/search-executions-summary.json';
import searchPreferencesFixture from '@contracts/fixtures/engineering/search-preferences.json';
import knowledgeRegistryEntry from '@contracts/fixtures/engineering/knowledge-registry-entry.json';
import knowledgeRegistryImport from '@contracts/fixtures/engineering/knowledge-registry-import.json';
import knowledgeRegistryList from '@contracts/fixtures/engineering/knowledge-registry-list.json';
import knowledgeRegistryPublishPlan from '@contracts/fixtures/engineering/knowledge-registry-publish-plan.json';
import knowledgeRegistryRepository from '@contracts/fixtures/engineering/knowledge-registry-repository.json';
import knowledgeSharedCheck from '@contracts/fixtures/engineering/knowledge-shared-check.json';
import knowledgeSharedConsumptionClosed from '@contracts/fixtures/engineering/knowledge-shared-consumption-closed.json';
import knowledgeSharedConsumption from '@contracts/fixtures/engineering/knowledge-shared-consumption.json';
import knowledgeSharedEntry from '@contracts/fixtures/engineering/knowledge-shared-entry.json';
import knowledgeSharedList from '@contracts/fixtures/engineering/knowledge-shared-list.json';
import engineeringArchitecture from '@contracts/fixtures/engineering/architecture.json';
import engineeringModernization from '@contracts/fixtures/engineering/modernization.json';
import engineeringRevisions from '@contracts/fixtures/engineering/revisions.json';
import engineeringProfile from '@contracts/fixtures/engineering/profile.json';
import applyResult from '@contracts/fixtures/golden/apply-result.json';
import discovery from '@contracts/fixtures/golden/discovery.json';
import plan from '@contracts/fixtures/golden/plan.json';
import revertResult from '@contracts/fixtures/golden/revert-result.json';
import validateResult from '@contracts/fixtures/golden/validate-result.json';
import workflowSnapshot from '@contracts/fixtures/golden/workflow-snapshot.json';
import workflowSnapshotImpact from '@contracts/fixtures/golden/workflow-snapshot-impact.json';
import integrationCatalog from '@contracts/fixtures/integrations/catalog.json';
import integrationConnections from '@contracts/fixtures/integrations/connections.json';
import integrationHistory from '@contracts/fixtures/integrations/history.json';
import integrationList from '@contracts/fixtures/integrations/integrations.json';
import integrationOAuthCompleted from '@contracts/fixtures/integrations/oauth-completed.json';
import integrationOAuthCompletedTimeout from '@contracts/fixtures/integrations/oauth-completed-timeout.json';
import integrationOAuthConnection from '@contracts/fixtures/integrations/oauth-connection.json';
import integrationOAuthLogin from '@contracts/fixtures/integrations/oauth-login.json';
import integrationReach from '@contracts/fixtures/integrations/reach.json';
import modelConnectionError from '@contracts/fixtures/models/connection-error.json';
import modelConnectionMulti from '@contracts/fixtures/models/connection-multi.json';
import modelConnectionPurposes from '@contracts/fixtures/models/connection-purposes.json';
import conversationTurnAnswered from '@contracts/fixtures/conversation/turn-answered.json';
import conversationTurnSearched from '@contracts/fixtures/conversation/turn-searched.json';
import modelConnection from '@contracts/fixtures/models/connection.json';
import assistantAnswer from '@contracts/fixtures/management/assistant-answer.json';
import assistantEvidence from '@contracts/fixtures/management/assistant-evidence.json';
import managementForecast from '@contracts/fixtures/management/forecast.json';
import managementMetrics from '@contracts/fixtures/management/metrics.json';
import managementPortfolio from '@contracts/fixtures/management/portfolio.json';
import destinationFixture from '@contracts/fixtures/engineering/modernization-destination.json';
import destinationDecisions from '@contracts/fixtures/engineering/modernization-destination-decisions.json';
import destinationRecord from '@contracts/fixtures/engineering/modernization-destination-record.json';
import pairCreateFixture from '@contracts/fixtures/engineering/modernization-pair-create.json';
import pairRemoveFixture from '@contracts/fixtures/engineering/modernization-pair-remove.json';
import pairsFixture from '@contracts/fixtures/engineering/modernization-pairs.json';
import parityDeclareFixture from '@contracts/fixtures/engineering/modernization-parity-declare.json';
import parityFixture from '@contracts/fixtures/engineering/modernization-parity.json';
import decisionGet from '@contracts/fixtures/management/decision-get.json';
import decisionList from '@contracts/fixtures/management/decision-list.json';
import decisionRecord from '@contracts/fixtures/management/decision-record.json';
import managementMilestones from '@contracts/fixtures/management/milestones.json';
import managementWorkItems from '@contracts/fixtures/management/workitems.json';
import managementTaskDelivery from '@contracts/fixtures/management/taskdelivery.json';
import agentActivityFixture from '@contracts/fixtures/taskenv/agent.json';
import projectHarnessFixture from '@contracts/fixtures/taskenv/harness.json';
import executionIntelligenceFixture from '@contracts/fixtures/taskenv/intelligence.json';
import taskEnvironmentStatus from '@contracts/fixtures/taskenv/status.json';
import managementReport from '@contracts/fixtures/management/report.json';
import managementRiskHistory from '@contracts/fixtures/management/risk-history.json';
import managementRisks from '@contracts/fixtures/management/risks.json';
import permissionRuleAdd from '@contracts/fixtures/permissions/rule-add.json';
import permissionRuleList from '@contracts/fixtures/permissions/rule-list.json';
import permissionRuleRevoke from '@contracts/fixtures/permissions/rule-revoke.json';
import runDetail from '@contracts/fixtures/runs/run-detail.json';
import runLink from '@contracts/fixtures/runs/run-link.json';
import runLinked from '@contracts/fixtures/runs/run-linked.json';
import runList from '@contracts/fixtures/runs/run-list.json';
import runListEstimate from '@contracts/fixtures/runs/run-list-estimate.json';
import runListVerdict from '@contracts/fixtures/runs/run-list-verdict.json';
import runOutcomes from '@contracts/fixtures/runs/run-outcomes.json';
import runUsage from '@contracts/fixtures/runs/run-usage.json';
import evalCompleted from '@contracts/fixtures/valid/event.eval.completed.json';
import evalStarted from '@contracts/fixtures/valid/event.eval.started.json';
import runPlan from '@contracts/fixtures/valid/event.run.plan.json';
import stepStarted from '@contracts/fixtures/valid/event.step.started.json';
import workflowStarted from '@contracts/fixtures/valid/event.workflow.started.json';

import {
  cloudCatalogSchema,
  cloudConnectionListSchema,
  CLOUD_LOGIN_COMPLETED_EVENT,
  CLOUD_LOGIN_PROMPT_EVENT,
  cloudLinkListSchema,
  cloudLoginCompletedDataSchema,
  cloudLoginPromptDataSchema,
  cloudLoginSchema,
  cloudReadResultSchema,
  iacArchitectDraftSchema,
  iacArchitectProposalSchema,
  iacBootstrapPlanSchema,
  iacCostEstimateSchema,
  iacGenerateOptionsSchema,
  iacGeneratePlanSchema,
  iacOperationResultSchema,
  iacPlanCostSchema,
  iacDriftScheduleSchema,
  iacLayoutSchema,
  iacStateReadSchema,
  iacStateReportSchema,
  iacOperationListSchema,
  iacRuntimeOfferResultSchema,
  iacRuntimeStatusResultSchema,
  assistantAnswerSchema,
  connectionListSchema,
  connectionReachListSchema,
  connectionSchema,
  OAUTH_COMPLETED_EVENT,
  oauthCompletedDataSchema,
  oauthLoginSchema,
  discoverySchema,
  evidencePackSchema,
  harnessCatalogSchema,
  modelConnectionSchema,
  conversationTurnResponseSchema,
  mcpInventorySchema,
  agentPolicySchema,
  harnessRevisionsSchema,
  harnessStatusSchema,
  integrationCatalogSchema,
  integrationListSchema,
  permissionRuleAddResultSchema,
  permissionRuleListSchema,
  permissionRuleRevokeResultSchema,
  portfolioSchema,
  projectForecastSchema,
  approvalAutoGrantedDataSchema,
  decisionGetSchema,
  modernizationDestinationRecordSchema,
  modernizationDestinationSchema,
  modernizationPairCreateSchema,
  modernizationPairListSchema,
  modernizationPairRemoveSchema,
  modernizationParityDeclareSchema,
  modernizationParitySchema,
  PARITY_STATES,
  decisionListSchema,
  decisionRecordResultSchema,
  projectMilestonesSchema,
  projectOpenItemsSchema,
  projectTaskDeliverySchema,
  agentActivityResultSchema,
  executionIntelligenceResultSchema,
  projectHarnessResultSchema,
  taskEnvironmentResultSchema,
  projectReportSchema,
  projectRiskHistorySchema,
  projectMetricsSchema,
  projectRisksSchema,
  planSchema,
  profileResultSchema,
  aiToolListSchema,
  agentRunResultSchema,
  ideConnectionSchema,
  ideDiagnosticsResponseSchema,
  bootCapabilitiesSchema,
  bootListSchema,
  bootResponseSchema,
  contextReviewSchema,
  taskContextSchema,
  contextFocusSchema,
  routineListSchema,
  securityPlanSchema,
  securityReportSchema,
  ideaDraftSchema,
  ideaPlanSchema,
  ideaBacklogView,
  ideaSpecificationView,
  ideaArchitectureView,
  projectDesignSchema,
  projectScaffoldSchema,
  projectScopeSchema,
  projectArchitectureSchema,
  projectModernizationSchema,
  knowledgeRefreshSchema,
  knowledgeRefreshStatusSchema,
  contextDeliveryEffectSchema,
  contextDeliveryListSchema,
  contextDeliveryResultSchema,
  searchEvalDatasetResultSchema,
  searchEvalRunListSchema,
  searchEvalRunResultSchema,
  searchExecutionListSchema,
  searchExecutionResultEnvelopeSchema,
  searchPreferencesSchema,
  searchSummaryResultSchema,
  knowledgeRegistryEntrySchema,
  knowledgeRegistryListSchema,
  repositoryImportSchema,
  repositoryPlanSchema,
  repositoryStatusSchema,
  sharedCheckSchema,
  sharedConsumptionSchema,
  sharedEntryResultSchema,
  sharedListSchema,
  projectKnowledgeSchema,
  knowledgeGraphSchema,
  knowledgeSearchSchema,
  knowledgeReachSchema,
  knowledgeSeriesSchema,
  knowledgeMapSchema,
  portfolioAnswerSchema,
  portfolioEvidenceSchema,
  projectAuditTrailSchema,
  projectInvestigationSchema,
  executionTracesSchema,
  projectTimelineSchema,
  runDetailSchema,
  linkedItemsResultSchema,
  runEventSchema,
  runLinksResultSchema,
  runListSchema,
  runOutcomesSchema,
  runResultSchema,
  runSnapshotSchema,
  runUsageSchema,
  syncHistorySchema,
  workflowSnapshotSchema,
  workflowStartParamsSchema,
  workflowStartResultSchema
} from '.';

/** As fixtures são geradas pelo motor real (MARILIZ_UPDATE_GOLDEN=1 dotnet test). Se o formato mudar, este teste falha. */
describe('contrato do motor (fixtures golden)', () => {
  it('descoberta', () => {
    const parsed = discoverySchema.parse(discovery);
    expect(parsed.stacks[0]).toMatchObject({ id: 'dotnet', version: 'net10.0', confidence: 'high' });
    expect(parsed.specification.state).toBe('not_installed');
  });

  it('descoberta traz os nomes de arquivo do Harness do projeto', () => {
    expect(discoverySchema.parse(discovery).naming).toMatchObject({
      declaration: 'spock.yaml',
      proposal: '.spock/proposal.json',
      harnessEngineerAgent: '.claude/agents/spock-harness-engineer.md'
    });
  });

  it('retrato de um pedido de engenharia de verdade, com eventos e resultado', () => {
    const parsed = workflowSnapshotSchema.parse(workflowSnapshot);
    expect(parsed.kind).toBe('workflow');
    expect(parsed.events.map((event) => event.type)).toContain('workflow.completed');
    expect(parsed.result?.kind).toBe('workflow');
    expect(parsed.result?.limitations.length).toBeGreaterThan(0);
    // O frescor sai do motor na leitura do retrato; as referências da Organização não são arquivos do projeto e ficam sem conferir.
    expect(parsed.result?.evidence.length).toBeGreaterThan(0);
    expect(parsed.result?.evidence.every((item) => item.freshness === 'unknown')).toBe(true);
  });

  it('frescor da evidência: aceita os quatro estados, dispensa o campo e trata valor novo do motor como não conferido', () => {
    const read = (freshness?: unknown) => {
      const snapshot = structuredClone(workflowSnapshot) as { result: { evidence: Record<string, unknown>[] } };
      const item = snapshot.result.evidence[0]!;
      if (freshness === undefined) delete item.freshness;
      else item.freshness = freshness;
      return workflowSnapshotSchema.parse(snapshot).result?.evidence[0]?.freshness;
    };

    for (const state of ['current', 'changed', 'missing', 'unknown'] as const) expect(read(state)).toBe(state);
    expect(read()).toBeUndefined();
    expect(read('stale-v2')).toBe('unknown');
  });

  it('retrato com impacto traz as dependências gravadas na execução, e o sem impacto segue sem o campo', () => {
    const parsed = workflowSnapshotSchema.parse(workflowSnapshotImpact);
    const graph = parsed.result?.dependencyGraph;
    // O motor grava o grafo v2 (ai.ack.v4): quem depende vem com a distância, a força e o arquivo por onde o caminho passou.
    expect(graph?.schema).toBe('engineering.impact.graph.v2');
    expect(graph?.source).toBe('index');
    expect(graph?.files.map((file) => file.state)).toEqual(['read', 'read']);
    expect(graph?.files[0]?.dependents.items[0]).toMatchObject({
      file: 'src/Loja/Pedidos/Fechamento.cs',
      kind: 'uses',
      distance: 1,
      via: 'src/Loja/Frete/Tabela.cs'
    });
    if (graph?.schema !== 'engineering.impact.graph.v2') throw new Error('esperava o v2');
    expect(graph.blindSpots.length).toBeGreaterThan(0);
    expect(workflowSnapshotSchema.parse(workflowSnapshot).result?.dependencyGraph).toBeUndefined();
  });

  it('dependências gravadas no v2: lê distância, força, via, corte e pontos cegos, e uma força nova do motor vale como a mais fraca', () => {
    const v2 = (edit: (node: Record<string, unknown>) => void = () => undefined) => {
      const snapshot = structuredClone(workflowSnapshotImpact) as {
        result: { dependencyGraph: Record<string, unknown> };
      };
      const graph = snapshot.result.dependencyGraph as {
        files: { dependents: { items: Record<string, unknown>[] } }[];
      };
      const node = {
        file: 'src/Loja/Relatorios/Mensal.cs',
        kind: 'uses',
        distance: 2,
        strength: 'probable',
        pathConfidence: 'inferred',
        via: 'src/Loja/Pedidos/Fechamento.cs'
      };
      edit(node);
      graph.files[0]!.dependents.items = [node];
      Object.assign(graph, {
        schema: 'engineering.impact.graph.v2',
        depth: 2,
        graphRevision: 7,
        cut: { byDepth: [{ depth: 2, omitted: 3 }], byTotal: 1, omitted: 4 },
        blindSpots: [{ kind: 'approximation', detail: 'O mapa é uma aproximação.', where: null }],
        stale: { checked: false, files: [] }
      });
      return snapshot;
    };

    const graph = workflowSnapshotSchema.parse(v2()).result?.dependencyGraph;
    expect(graph?.schema).toBe('engineering.impact.graph.v2');
    if (graph?.schema !== 'engineering.impact.graph.v2') throw new Error('esperava o v2');
    expect(graph.files[0]?.dependents.items[0]).toEqual({
      file: 'src/Loja/Relatorios/Mensal.cs',
      kind: 'uses',
      distance: 2,
      strength: 'probable',
      pathConfidence: 'inferred',
      via: 'src/Loja/Pedidos/Fechamento.cs'
    });
    expect(graph.cut.omitted).toBe(4);
    expect(graph.blindSpots[0]).toEqual({ kind: 'approximation', detail: 'O mapa é uma aproximação.', where: null });

    const unknownStrength = workflowSnapshotSchema.parse(v2((node) => (node.strength = 'quase-certa'))).result
      ?.dependencyGraph;
    expect(
      unknownStrength?.schema === 'engineering.impact.graph.v2' &&
        unknownStrength.files[0]?.dependents.items[0]?.strength
    ).toBe('possible');
    expect(workflowSnapshotSchema.safeParse(v2((node) => delete node.distance)).success).toBe(false);
  });

  it('dependências gravadas: estado que o motor ainda não conhece vale como não lido, e tipo desconhecido recusa o retrato', () => {
    const edited = (edit: (graph: { files: Record<string, unknown>[] }) => void) => {
      const snapshot = structuredClone(workflowSnapshotImpact) as {
        result: { dependencyGraph: { files: Record<string, unknown>[] } };
      };
      edit(snapshot.result.dependencyGraph);
      return snapshot;
    };

    const unknownState = edited((graph) => (graph.files[0]!.state = 'lido-de-outro-jeito'));
    expect(workflowSnapshotSchema.parse(unknownState).result?.dependencyGraph?.files[0]?.state).toBe('notRead');
    const unknownKind = edited(
      (graph) => ((graph.files[1]!.dependencies as { items: { kind: string }[] }).items[0]!.kind = 'calls')
    );
    expect(workflowSnapshotSchema.safeParse(unknownKind).success).toBe(false);
  });

  it('plano, com comando planejado e conflito com diff', () => {
    const parsed = planSchema.parse(plan);
    expect(parsed.commands[0]).toMatchObject({ id: 'specification-install', executable: 'npx' });
    expect(parsed.commands[0]?.effects).toContain('write_local');
    const conflict = parsed.changes.find((c) => c.action === 'conflict');
    expect(conflict?.path).toBe('.claude/agents/spock-code-reviewer.md');
    expect(conflict?.diff).toContain('@@');
  });

  it('resultado de aplicação com Evals e os quatro estados do contrato', () => {
    const parsed = runResultSchema.parse(applyResult);
    expect(parsed.outcome).toBe('completed');
    const statuses = new Set(parsed.validation?.results.map((r) => r.status));
    expect(statuses.has('passed')).toBe(true);
    expect(statuses.has('not_run')).toBe(true);
    expect(parsed.rollbackAvailable).toBe(true);
  });

  it('resultado de validação, de reversão e de falha', () => {
    expect(runResultSchema.parse(validateResult).kind).toBe('validate');
    expect(runResultSchema.parse(revertResult)).toMatchObject({ kind: 'revert', verified: true });
    expect(runResultSchema.parse(applyFailure).error?.code).toBe('COMMAND_FAILED');
  });

  it('snapshot de execução com resultado ainda ausente', () => {
    const snapshot = {
      runId: 'run-1',
      projectId: 'p-1',
      kind: 'apply',
      state: 'running',
      lastSeq: 3,
      events: [{ seq: 0, type: 'run.state', data: { state: 'running' } }],
      result: null
    };
    expect(runSnapshotSchema.parse(snapshot).result).toBeNull();
  });

  it('workflow.start: parâmetros e resultado alinhados ao contrato', () => {
    expect(
      workflowStartParamsSchema.parse({
        projectId: 'p-000000000000',
        input: { goal: 'descrever o projeto', impact: true, requiresApproval: false }
      })
    ).toMatchObject({ projectId: 'p-000000000000' });
    expect(workflowStartResultSchema.parse({ runId: 'run-1' }).runId).toBe('run-1');
    expect(() => workflowStartParamsSchema.parse({ projectId: 'p-1', extra: true })).toThrow();
  });

  it('evento workflow.started no canal que a interface já escuta', () => {
    const parsed = runEventSchema.parse(workflowStarted);
    expect(parsed.type).toBe('workflow.started');
    expect(parsed.data.workflowId).toBe('engineering.request.v1');
    expect(parsed.data.status).toBe('started');
  });

  it('eventos de etapas e de Evals: o carimbo `at` passa pelo schema e não é descartado', () => {
    expect(runEventSchema.parse(stepStarted).at).toBe('2026-11-05T12:30:00.123Z');
    expect(runEventSchema.parse(runPlan).data.steps).toHaveLength(6);
    expect(runEventSchema.parse(evalStarted).data).toMatchObject({ id: 'EV-AGENT-001', kind: 'deterministic' });
    expect(runEventSchema.parse(evalCompleted).data).toMatchObject({ id: 'EV-AGENT-001', status: 'passed' });
    // Motor antigo: sem `at`, o evento continua válido.
    expect(runEventSchema.parse(workflowStarted).at).toBeUndefined();
  });

  it('rejeita um formato inesperado em vez de aceitar em silêncio', () => {
    expect(() => planSchema.parse({ ...plan, changes: [{ ...plan.changes[0], action: 'explode' }] })).toThrow();
    expect(() =>
      discoverySchema.parse({ ...discovery, specification: { ...discovery.specification, state: 'quase' } })
    ).toThrow();
    expect(() => runResultSchema.parse({ ...applyResult, outcome: 'otimo' })).toThrow();
  });
});

/** Geradas pelo motor real em IntegrationHubTests (MARILIZ_UPDATE_GOLDEN=1 dotnet test). */
describe('contrato da central de integrações (fixtures do motor)', () => {
  it('catálogo de conectores, com os campos que a interface desenha', () => {
    const parsed = integrationCatalogSchema.parse(integrationCatalog);
    expect(parsed.connectors.map((connector) => connector.provider)).toEqual(['github', 'jira']);
    expect(parsed.connectors[1]?.settings.map((field) => field.name)).toEqual(['site', 'email']);
  });

  it('o login pela conta só existe no Jira e avisa o que ele não traz', () => {
    const [github, jira] = integrationCatalogSchema.parse(integrationCatalog).connectors;
    expect(github?.oauth).toBeNull();
    expect(jira?.oauth?.label).toBe('Entrar com a conta Atlassian');
    expect(jira?.oauth?.settings.map((field) => field.name)).toEqual(['site']);
    expect(jira?.oauth?.scopes).toContain('offline_access');
    expect(jira?.oauth?.limits.join(' ')).toContain('prazo');
  });

  it('o login pela conta: conexão criada, endereço de autorização e avisos de término', () => {
    expect(connectionSchema.parse(integrationOAuthConnection.connection)).toMatchObject({
      credentialSource: 'oauth',
      status: 'connected',
      settings: { accessMode: 'oauth' }
    });
    const login = oauthLoginSchema.parse(integrationOAuthLogin).login;
    expect(new URL(login.authorizationUrl).host).toBe('auth.atlassian.com');
    expect(oauthCompletedDataSchema.parse(integrationOAuthCompleted.data)).toMatchObject({ status: 'connected' });
    expect(oauthCompletedDataSchema.parse(integrationOAuthCompletedTimeout.data)).toMatchObject({
      status: 'failed',
      error: 'INTEGRATION_OAUTH_TIMEOUT'
    });
    expect(integrationOAuthCompleted.type).toBe(OAUTH_COMPLETED_EVENT);
    // Nenhum aviso nem resposta do login carrega token, código ou verificador.
    const text = JSON.stringify([
      integrationOAuthCompleted,
      integrationOAuthCompletedTimeout,
      integrationOAuthConnection
    ]);
    expect(text).not.toMatch(/access-|refresh-|code_verifier|client_secret/i);
  });

  it('conexões sem nenhum campo de credencial', () => {
    const parsed = connectionListSchema.parse(integrationConnections);
    expect(parsed.connections[0]).toMatchObject({ provider: 'github', status: 'connected', projects: 1 });
    // `credentialSource: "token"` diz de onde vem a credencial, não a carrega: o que não pode aparecer é um campo dela.
    const withoutSource = JSON.stringify(integrationConnections).replaceAll(/"credentialSource":"\w+"/g, '');
    expect(withoutSource).not.toMatch(/secret|token|password/i);
  });

  it('vínculo do projeto com recorte, política fechada e resumo do sincronizado', () => {
    const [integration] = integrationListSchema.parse(integrationList).integrations;
    expect(integration?.scope).toEqual({
      resource: 'acme/app',
      resourceName: 'acme/app',
      dataKinds: ['issues', 'pullRequests']
    });
    expect(integration?.policy.feedsKnowledge).toBe(false);
    expect(integration?.policy.ide).toBe('summary');
    expect(integration?.items).toMatchObject({ total: 2, byStatusCategory: { done: 1, todo: 1 } });
  });

  it('histórico de sincronizações', () => {
    expect(syncHistorySchema.parse(integrationHistory).syncs[0]).toMatchObject({ status: 'succeeded', fetched: 2 });
  });
});

describe('contrato da visão gerencial (fixtures do motor)', () => {
  it('indicadores por tipo, com motivo quando não há valor', () => {
    const parsed = projectMetricsSchema.parse(managementMetrics);
    expect(parsed.kinds.map((kind) => kind.kind)).toEqual(['issues', 'pullRequests']);
    expect(parsed.kinds[0]?.throughput.weeks).toHaveLength(parsed.periodWeeks);
    expect(parsed.kinds[0]?.overdue).toMatchObject({ value: null, unavailable: expect.any(String) });
  });

  it('portfólio com uma linha por projeto e os pontos de atenção', () => {
    const parsed = portfolioSchema.parse(managementPortfolio);
    expect(parsed.projects.map((project) => project.signals.map((signal) => signal.id))).toEqual([[], ['no-sources']]);
  });
});

describe('contrato de previsão e riscos (fixtures do motor)', () => {
  it('previsão com três cenários, confiança e premissas; sem base, motivo e nenhum cenário', () => {
    const parsed = projectForecastSchema.parse(managementForecast);
    const [issues, pullRequests] = parsed.kinds;
    expect(issues?.scenarios.map((scenario) => scenario.percentile)).toEqual([15, 50, 85]);
    expect(issues?.confidence).not.toBeNull();
    expect(pullRequests).toMatchObject({ scenarios: [], confidence: null, unavailable: expect.any(String) });
    expect(parsed.assumptions.length).toBeGreaterThan(0);
  });

  it('riscos por regra, com evidências, itens e origem explícita', () => {
    const parsed = projectRisksSchema.parse(managementRisks);
    expect(parsed.risks.map((risk) => risk.id)).toEqual(['overdue', 'blocked', 'review-queue']);
    expect(parsed.risks[1]).toMatchObject({ severity: 'low', items: [{ externalId: 'A-2' }] });
    expect(parsed.rulesEvaluated).toContain('blocked');
    expect(parsed.risks.every((risk) => risk.origin === 'rule' && risk.evidence.length > 0)).toBe(true);
  });
});

describe('contrato do assistente gerencial (fixtures do motor)', () => {
  it('pacote de evidências com ids e o que ficou de fora', () => {
    const parsed = evidencePackSchema.parse(assistantEvidence);
    expect(parsed.facts.some((fact) => fact.id === 'flow.issues.throughput')).toBe(true);
    expect(parsed.withheld.join(' ')).toContain('Nenhum código');
  });

  it('resposta separada em seções, cada afirmação com fatos citados', () => {
    const parsed = assistantAnswerSchema.parse(assistantAnswer);
    const statements = [...parsed.observed, ...parsed.calculations, ...parsed.inferences, ...parsed.recommendations];
    const cited = new Set(parsed.evidence.map((fact) => fact.id));
    expect(statements.length).toBeGreaterThan(0);
    expect(statements.every((statement) => statement.evidence.every((id) => cited.has(id)))).toBe(true);
  });
});

describe('contrato do perfil tecnológico (fixture do motor)', () => {
  it('tecnologias com categoria e cobertura do Harness vindas do motor, e o histórico', () => {
    const { profile } = profileResultSchema.parse(engineeringProfile);
    expect(profile?.technologies[0]).toMatchObject({ id: 'nextjs', category: 'Framework web' });
    expect(profile?.harness[0]?.covered).toBe(true);
    expect(profile?.history[0]?.kind).toBe('created');
  });
});

describe('contrato da arquitetura do projeto (fixture do motor)', () => {
  it('análise com evidência e avaliação do agente conferida, com a classificação de cada divergência', () => {
    const { report, assessment, assessmentPath } =
      projectArchitectureSchema.parse(engineeringArchitecture).architecture;
    expect(report.findings.map((finding) => finding.code)).toEqual(['dependency-direction', 'untested-project']);
    expect(assessmentPath).toBe('.spock/architecture-assessment.json');
    expect(assessment?.valid).toBe(true);
    expect(assessment?.divergences.map((divergence) => `${divergence.id}:${divergence.classification}`)).toEqual([
      'D1:risk'
    ]);
    expect(assessment?.checks.every((check) => check.passed)).toBe(true);
  });
});

describe('contrato do plano de modernização (fixture do motor)', () => {
  it('plano conferido contra a avaliação, com a decisão da pessoa por passo', () => {
    const { assessment, plan, planPath, steps } =
      projectModernizationSchema.parse(engineeringModernization).modernization;
    expect(planPath).toBe('.spock/modernization-plan.json');
    expect(assessment?.divergences.map((divergence) => divergence.id)).toEqual(['D1', 'D2']);
    expect(plan?.valid).toBe(true);
    expect(plan?.checks).toHaveLength(17);
    expect(plan?.steps.map((step) => `${step.id}:${step.kind}:${step.dependsOn.join(',')}`)).toEqual([
      'S1:incremental:',
      'S2:incremental:S1'
    ]);
    expect(steps.map((step) => `${step.stepId}:${step.status}`)).toEqual(['S1:approved', 'S2:pending']);
    // Plano sem vínculo com funcionalidade: os campos novos vêm nulos e nada muda na leitura.
    expect(plan?.pairId).toBeNull();
    expect(plan?.steps.map((step) => step.capability)).toEqual([null, null]);
    expect(steps.map((step) => step.completion)).toEqual([null, null]);
  });
});

describe('contrato do mapa do conhecimento (fixture do motor)', () => {
  it('relações por tipo, linguagens sem extrator, arestas do motor e o histórico lido', () => {
    const parsed = knowledgeMapSchema.parse(engineeringKnowledgeMap);
    expect(parsed.state).toBe('read');
    expect(parsed.relations).toEqual({ imports: 1, uses: 1, tests: 1 });
    expect(parsed.unmapped).toEqual([{ language: 'go', files: 1 }]);
    expect(parsed.dependentsLimit).toBe(200);
    expect(parsed.links).toMatchObject({ anchors: 2, includes: 2 });
    expect(parsed.history).toMatchObject({ commits: 2, head: '0123456789' });
    expect(parsed.history.readAt).not.toBeNull();
  });
});

describe('contrato do mapa da cena (fixture do motor)', () => {
  it('a visão geral traz os módulos com evidência e o que liga um ao outro, e nenhum módulo', () => {
    const parsed = knowledgeGraphSchema.parse(engineeringKnowledgeGraphOverview);
    expect(parsed.state).toBe('read');
    expect(parsed.module).toBeNull();
    expect(parsed.overview?.modules.map((module) => module.id)).toEqual(['src/Loja', 'web/src', 'legado', 'tests']);
    expect(parsed.overview?.modules[0]).toMatchObject({ files: 2, internal: 1, commits: 2, anchored: 2 });
    expect(parsed.overview?.modules.find((module) => module.id === 'legado')?.unmapped).toBe(1);
    expect(parsed.overview?.links).toEqual([
      { source: 'tests', target: 'src/Loja', kind: 'tests', count: 1, ambiguous: 0 }
    ]);
    expect(parsed.overview?.modules.every((module) => module.edgesCut === 0)).toBe(true);
  });

  it('o módulo traz os arquivos por grau, as relações dentro dele e o que chega de fora, e nenhuma visão geral', () => {
    const parsed = knowledgeGraphSchema.parse(engineeringKnowledgeGraphModule);
    expect(parsed.overview).toBeNull();
    expect(parsed.module?.members).toBe(2);
    expect(parsed.module?.files.map((file) => file.path)).toEqual([
      'src/Loja/Pedidos/Fechamento.cs',
      'src/Loja/Frete/Tabela.cs'
    ]);
    expect(parsed.module?.links).toEqual([
      {
        source: 'src/Loja/Pedidos/Fechamento.cs',
        target: 'src/Loja/Frete/Tabela.cs',
        kind: 'uses',
        confidence: 'inferred',
        candidates: [],
        candidatesTotal: 0
      }
    ]);
    expect(parsed.module?.files.every((file) => file.edgesDropped === 0)).toBe(true);
    expect(parsed.module?.external).toEqual([
      { file: 'src/Loja/Pedidos/Fechamento.cs', module: 'tests', kind: 'tests', direction: 'in', count: 1 }
    ]);
  });
});

describe('contrato da busca por conteúdo do mapa (fixture do motor)', () => {
  it('traz o arquivo, a linha e o título do trecho, e nenhum corpo', () => {
    const parsed = knowledgeSearchSchema.parse(engineeringKnowledgeSearch);
    expect(parsed.state).toBe('read');
    expect(parsed.hits).toEqual([
      {
        path: 'src/Loja/Pedidos/Fechamento.cs',
        startLine: 5,
        heading: 'Fechamento.ConsolidaRomaneio',
        stale: false,
        kind: 'file'
      }
    ]);
    expect(parsed.found).toBe(parsed.hits.length);
    expect(parsed.languageNote).toBeNull();
  });

  it('traz o aviso de idioma como texto pronto, ou nulo, e recusa a resposta sem o campo', () => {
    const note = 'A pergunta parece estar em português, e o código deste projeto está em inglês.';
    expect(knowledgeSearchSchema.parse({ ...engineeringKnowledgeSearch, languageNote: note }).languageNote).toBe(note);
    const without: Record<string, unknown> = { ...engineeringKnowledgeSearch };
    delete without.languageNote;
    expect(knowledgeSearchSchema.safeParse(without).success).toBe(false);
  });

  it('a resposta de antes, sem áreas pedidas, não traz contagem', () => {
    expect(knowledgeSearchSchema.parse(engineeringKnowledgeSearch).counts).toBeUndefined();
  });

  it('com áreas pedidas traz a contagem do índice por área, com a janela e o "pelo menos"', () => {
    const parsed = knowledgeSearchSchema.parse(engineeringKnowledgeSearchAreas);
    expect(parsed.hits.map((hit) => hit.kind)).toEqual(['decision']);
    expect(parsed.counts?.window).toBe(50);
    expect(parsed.counts?.areas.map((item) => item.area)).toEqual([
      'file',
      'decision',
      'reference',
      'analysis',
      'activity',
      'knowledge',
      'shared',
      'work'
    ]);
    expect(parsed.counts?.areas.find((item) => item.area === 'decision')).toEqual({
      area: 'decision',
      count: 1,
      atLeast: false
    });
    for (const item of parsed.counts?.areas ?? []) {
      expect(item.count).toBeLessThanOrEqual(parsed.counts?.window ?? 0);
      expect(item.atLeast).toBe(item.count === parsed.counts?.window);
    }
  });

  it('recusa uma contagem sem o campo atLeast', () => {
    const counts = { window: 50, areas: [{ area: 'file', count: 3 }] };
    expect(knowledgeSearchSchema.safeParse({ ...engineeringKnowledgeSearchAreas, counts }).success).toBe(false);
  });

  it('recusa um estado que o motor não diz e aceita a resposta sem índice, sem trechos', () => {
    expect(knowledgeSearchSchema.safeParse({ ...engineeringKnowledgeSearch, state: 'talvez' }).success).toBe(false);
    expect(
      knowledgeSearchSchema.parse({
        projectId: 'p-1',
        state: 'notIndexed',
        found: 0,
        withheld: 0,
        hits: [],
        languageNote: null
      }).hits
    ).toEqual([]);
  });
});

describe('contrato do impacto de um arquivo do mapa (fixture do motor)', () => {
  const report = () => structuredClone(engineeringKnowledgeReach.report);

  it('traz distância, força, rota, evidência, testes, corte, o que mudou e pontos cegos, sem nenhum campo de probabilidade', () => {
    const parsed = knowledgeReachSchema.parse(engineeringKnowledgeReach);
    expect(parsed.state).toBe('read');
    const direct = parsed.report?.dependents[0];
    expect(direct?.way).toMatchObject({ distance: 1, strength: 'probable', pathConfidence: 'inferred' });
    expect(direct?.way.route).toEqual(['src/Loja/Frete/Tabela.cs', 'src/Loja/Pedidos/Fechamento.cs']);
    expect(parsed.report?.reach.tests[0]?.way.distance).toBe(2);
    expect(parsed.report?.reach.stale).toEqual({ checked: true, files: [] });
    expect(parsed.report?.reach.blindSpots.length).toBeGreaterThan(0);
    // A força é uma faixa nomeada: nada na resposta se chama chance, probabilidade ou pontuação.
    expect(JSON.stringify(engineeringKnowledgeReach)).not.toMatch(/probability|chance|score|confidenceValue/i);
  });

  it('uma faixa que esta versão não conhece vale como a mais fraca e uma relação fora do vocabulário é recusada', () => {
    const odd = report();
    odd.dependents[0]!.way.strength = 'certain' as never;
    expect(
      knowledgeReachSchema.parse({ ...engineeringKnowledgeReach, report: odd }).report?.dependents[0]?.way.strength
    ).toBe('possible');

    const mention = report();
    mention.dependents[0]!.kind = 'mention' as never;
    expect(knowledgeReachSchema.safeParse({ ...engineeringKnowledgeReach, report: mention }).success).toBe(false);
  });

  it('recusa uma resposta sem ponto cego: ela pareceria uma garantia que o mapa não dá', () => {
    const empty = report();
    empty.reach.blindSpots = [];
    expect(knowledgeReachSchema.safeParse({ ...engineeringKnowledgeReach, report: empty }).success).toBe(false);
  });

  it('aceita a resposta sem índice e sem inteligência local, sem relatório', () => {
    for (const state of ['notIndexed', 'unavailable'] as const) {
      expect(knowledgeReachSchema.parse({ projectId: 'p-1', state, report: null }).report).toBeNull();
    }
  });
});

describe('contrato da série de commits do mapa (fixture do motor)', () => {
  it('traz commits por mês do projeto e dos módulos, só contagens, e cada total confere com a soma dos meses', () => {
    const parsed = knowledgeSeriesSchema.parse(engineeringKnowledgeSeries);
    expect(parsed).toMatchObject({
      state: 'read',
      granularity: 'month',
      from: '2026-01',
      to: '2026-03',
      undated: 0,
      atCeiling: false
    });
    expect(parsed.project.reduce((sum, item) => sum + item.commits, 0)).toBe(parsed.commits);
    expect(parsed.modules.map((module) => module.id)).toEqual(['legado', 'src/Loja', 'web/src', 'tests']);
    for (const module of parsed.modules) {
      expect(module.months.reduce((sum, item) => sum + item.commits, 0)).toBe(module.total);
    }
  });

  it('recusa um mês fora do formato e aceita a resposta sem índice, sem meses', () => {
    expect(
      knowledgeSeriesSchema.safeParse({
        ...engineeringKnowledgeSeries,
        project: [{ month: '2026/01', commits: 1 }]
      }).success
    ).toBe(false);
    expect(
      knowledgeSeriesSchema.parse({
        projectId: 'p-1',
        state: 'notIndexed',
        granularity: 'month',
        from: null,
        to: null,
        commits: 0,
        undated: 0,
        atCeiling: false,
        project: [],
        modules: [],
        modulesCut: 0
      }).project
    ).toEqual([]);
  });
});

describe('contrato do conhecimento do projeto (fixture do motor)', () => {
  it('arquivos com estado no índice e exclusões com motivo, sem conteúdo', () => {
    const parsed = projectKnowledgeSchema.parse(engineeringKnowledge);
    expect(parsed.indexState).toBe('read');
    expect(parsed.files.map((file) => file.state)).toEqual(['indexed', 'outdated', 'pending']);
    expect(parsed.excluded[0]?.reason).toBe('secret');
    expect(parsed.cut.count).toBe(parsed.cut.examples.length);
    expect(parsed.cut.maxChars).toBeGreaterThan(0);
    expect(JSON.stringify(engineeringKnowledge)).not.toContain('AKIA');
  });

  it('a atualização do índice devolve o resultado e as contagens', () => {
    const parsed = knowledgeRefreshSchema.parse(engineeringKnowledgeRefresh);
    expect(parsed.outcome).toBe('updated');
    expect(parsed.pending).toBe(0);
    expect(parsed.documents).toBe(parsed.sources);
  });

  it('o andamento da atualização diz a etapa e quanto falta, e a atualização aceita "running"', () => {
    const parsed = knowledgeRefreshStatusSchema.parse(engineeringKnowledgeRefreshStatus);
    expect(parsed.progress?.stage).toBe('writing');
    expect(parsed.progress!.pending).toBeLessThanOrEqual(parsed.progress!.sources);
    expect(parsed.last).toBeNull();
    expect(
      knowledgeRefreshStatusSchema.parse({ ...engineeringKnowledgeRefreshStatus, progress: null }).progress
    ).toBeNull();
    expect(
      knowledgeRefreshSchema.parse({ ...engineeringKnowledgeRefresh, outcome: 'running', pending: 3 }).outcome
    ).toBe('running');
  });
});

describe('contrato do estado do Harness (fixture do motor)', () => {
  it('componentes do lock com o estado conferido no disco', () => {
    const parsed = harnessStatusSchema.parse(engineeringHarness);
    expect(parsed.applied).toBe(true);
    expect(parsed.components[0]).toMatchObject({ id: 'mariliz.agent.code-reviewer', state: 'modified' });
    expect(parsed.intact + parsed.kept + parsed.modified + parsed.missing).toBe(parsed.components.length);
  });
});

describe('contrato das revisões do Harness (fixture do motor)', () => {
  it('revisões numeradas, da mais recente para a mais antiga, com a reversão ligada à aplicação', () => {
    const parsed = harnessRevisionsSchema.parse(engineeringRevisions);
    expect(parsed.revisions.map((revision) => revision.number)).toEqual([3, 2, 1]);
    expect(parsed.revisions[0]).toMatchObject({ kind: 'revert', revertsRunId: parsed.revisions[1]?.runId });
  });
});

describe('contrato da central de execuções (fixtures do motor)', () => {
  it('lista da mais recente para a mais antiga, com o projeto e o estado de cada execução', () => {
    const parsed = runListSchema.parse(runList);
    expect(parsed.runs.map((run) => run.runId)).toEqual(['run-3', 'run-2', 'run-1']);
    expect(parsed.runs[0]).toMatchObject({ kind: 'workflow', state: 'awaiting_approval', live: false });
    expect(parsed.runs[1]?.error).toBe('O runtime de IA não respondeu.');
    expect(parsed.runs[2]).toMatchObject({ canRevert: true, operations: 1 });
    expect(parsed.summary).toEqual({ total: 3, running: 0, awaitingApproval: 1, completed: 1, failed: 1 });
    expect(parsed.nextCursor).toBeNull();
  });

  it('lista com poucas amostras traz só a contagem do grupo, sem número de duração', () => {
    const parsed = runListSchema.parse(runList);
    expect(parsed.durations).toEqual([
      { projectId: 'p-000000000001', kind: 'apply', samples: 1, status: 'insufficient' }
    ]);
  });

  it('lista com cinco execuções parecidas traz o tempo típico (mediana e quartis), e não o do grupo sem amostra', () => {
    const parsed = runListSchema.parse(runListEstimate);
    expect(parsed.durations).toEqual([
      {
        projectId: 'p-000000000001',
        kind: 'apply',
        samples: 5,
        status: 'ok',
        medianMs: 30_000,
        p25Ms: 20_000,
        p75Ms: 40_000
      },
      { projectId: 'p-000000000001', kind: 'validate', samples: 1, status: 'insufficient' }
    ]);
  });

  it('resultados por dia contam só terminadas, com dia sem execução em zeros e totais do recorte', () => {
    const parsed = runOutcomesSchema.parse(runOutcomes);
    expect(parsed).toMatchObject({ granularity: 'day', utcOffsetMinutes: -180, outsideBuckets: 0 });
    expect(parsed.totals).toEqual({ finished: 5, completed: 3, completedWithLimitations: 1, failed: 1 });
    expect(parsed.buckets.map((bucket) => bucket.start)).toEqual([
      '2026-11-10',
      '2026-11-11',
      '2026-11-12',
      '2026-11-13'
    ]);
    expect(parsed.buckets[2]).toEqual({ start: '2026-11-12', completed: 0, completedWithLimitations: 0, failed: 0 });
    expect(parsed.buckets.reduce((sum, bucket) => sum + bucket.failed, 0)).toBe(parsed.totals.failed);
  });

  it('lista de um motor sem o campo continua valendo, e um status novo não derruba a lista', () => {
    const older = { runs: runList.runs, nextCursor: runList.nextCursor, summary: runList.summary };
    expect(runListSchema.parse(older).durations).toBeUndefined();
    const parsed = runListSchema.parse({
      ...runList,
      durations: [{ projectId: 'p', kind: 'apply', samples: 2, status: 'novo' }]
    });
    expect(parsed.durations?.[0]?.status).toBe('novo');
  });

  it('lista traz o veredito de cada fonte, e "não se aplica" (nulo) não é "sem veredito" (status none)', () => {
    const verdicts = Object.fromEntries(
      runListSchema.parse(runListVerdict).runs.map((run) => [run.runId, run.verdict])
    );
    expect(verdicts['run-1']).toEqual({
      source: 'code_review',
      status: 'approved_with_warnings',
      reviewId: 'rv-1',
      blocking: 0
    });
    expect(verdicts['run-2']).toEqual({ source: 'judge', status: 'passed' });
    expect(verdicts['run-3']).toEqual({ source: 'judge', status: 'not_run' });
    expect(verdicts['run-4']).toEqual({ source: 'code_review', status: 'none' });
    expect(verdicts['run-5']).toBeNull();
  });

  it('lista de um motor sem veredito continua valendo, e uma fonte ou status novo não derruba a lista', () => {
    const older = runList.runs.map(({ verdict: _verdict, ...rest }) => rest);
    const parsed = runListSchema.parse({ ...runList, runs: older });
    expect(parsed.runs.every((run) => run.verdict === undefined)).toBe(true);

    const novel = runListSchema.parse({
      ...runList,
      runs: [{ ...runList.runs[0], verdict: { source: 'outra_fonte', status: 'novo' } }]
    });
    expect(novel.runs[0]?.verdict).toEqual({ source: 'outra_fonte', status: 'novo' });
  });

  it('detalhe com operações, passos e verificações, sem conteúdo gravável', () => {
    const parsed = runDetailSchema.parse(runDetail);
    expect(parsed.operations[0]).toMatchObject({ path: 'CLAUDE.md', status: 'applied' });
    expect(parsed.steps[0]).toMatchObject({ title: 'Aplicar', status: 'completed' });
    expect(parsed.evals[0]).toMatchObject({ id: 'e1', required: true });
    expect(parsed.eventCount).toBe(1);
    expect(parsed.summary.done).toMatchObject({ created: 1, stepsCompleted: 1, stepsTotal: 1 });
    expect(parsed.summary.validated).toMatchObject({ total: 1, passed: 1, requiredNotPassed: 0 });
    expect(JSON.stringify(runDetail)).not.toContain('"content"');
    expect(parsed.links).toEqual([]);
  });

  it('detalhe com a origem da aprovação de cada ação: pessoa, regra ou ninguém ainda', () => {
    const action = { id: 'act-a', kind: 'file.write', summary: 'Registrar', target: 'x.md', status: 'executed' };
    const parsed = runDetailSchema.parse({
      ...runDetail,
      actions: [
        { ...action, approvedBy: 'rule', ruleId: 'rul-0123456789ab' },
        { ...action, id: 'act-b', approvedBy: 'person', ruleId: null },
        { ...action, id: 'act-c', status: 'proposed', approvedBy: null, ruleId: null },
        { ...action, id: 'act-d' }
      ]
    });

    expect(parsed.actions.map((item) => [item.approvedBy, item.ruleId])).toEqual([
      ['rule', 'rul-0123456789ab'],
      ['person', null],
      [null, null],
      [null, null]
    ]);
  });

  it('uso de modelo em tokens, por projeto e por modelo, com custo estimado local', () => {
    const parsed = runUsageSchema.parse(runUsage);
    expect(parsed.totals).toMatchObject({
      runs: 3,
      calls: 8,
      inputTokens: 7000,
      outputTokens: 1350,
      runsWithoutBreakdown: 1
    });
    expect(parsed.costUsd).toBe(0.002145);
    expect(parsed.byProject.map((project) => project.projectId)).toEqual(['p-000000000002', 'p-000000000001']);
    expect(parsed.byProject[0]).toMatchObject({ runs: 2, sharedRuns: 1 });
    expect(parsed.byModel[0]).toMatchObject({
      provider: 'openai',
      model: 'gpt-4o-mini',
      purposes: ['assistant', 'workflow']
    });
    // Diário de antes de o modelo ser gravado: grupo próprio, sem provedor nem modelo inventados.
    expect(parsed.byModel.at(-1)).toMatchObject({ provider: null, model: null, purposes: [], calls: 4 });
  });

  it('caminho inverso: o item com as execuções ligadas a ele, da mais recente para a mais antiga', () => {
    const parsed = linkedItemsResultSchema.parse(runLinked);
    expect(parsed.items[0]).toMatchObject({ externalId: '41', title: 'Pagamento por Pix', available: true });
    expect(parsed.items[0]?.runs.map((run) => run.runId)).toEqual(['run-2', 'run-1']);
    expect(parsed.items[0]?.runs[0]).toMatchObject({ kind: 'workflow', state: 'failed' });
  });

  it('ligações com o item: título e situação do dado sincronizado, e o tipo do item', () => {
    const parsed = runLinksResultSchema.parse(runLink);
    expect(parsed.links[0]).toMatchObject({
      provider: 'github',
      kind: 'issues',
      externalId: '41',
      available: true,
      title: 'Pagamento por Pix',
      statusCategory: 'inProgress'
    });
  });
});

describe('contrato das tarefas abertas (fixture do motor)', () => {
  it('as tarefas abertas com chave, título, situação e a fonte de cada uma', () => {
    const parsed = projectOpenItemsSchema.parse(managementWorkItems);

    expect(parsed).toMatchObject({ complete: true, total: 2, limitations: [] });
    expect(parsed.items[0]).toMatchObject({
      key: 'APP-2',
      statusCategory: 'inProgress',
      priority: 'Alta',
      source: 'github'
    });
    expect(parsed.items[1]!.priority).toBeNull();
  });

  it('o ticket que o planejamento lê vem no item aberto, e o item sem ticket lido não inventa nada', () => {
    const parsed = projectOpenItemsSchema.parse(managementWorkItems);
    const [withTicket, plain] = parsed.items;

    expect(withTicket).toMatchObject({
      parentKey: 'APP-1',
      labels: ['billing'],
      components: ['faturamento'],
      subtasks: ['APP-20'],
      blockedBy: ['APP-3'],
      criteria: '- a nota sai com o total certo'
    });
    expect(withTicket!.description).toContain('src/Billing/Invoice.cs');
    expect(withTicket!.links).toEqual([
      {
        type: 'Blocks',
        direction: 'inward',
        relation: 'is blocked by',
        key: 'APP-3',
        title: 'Migrar tabela',
        status: 'In Progress'
      }
    ]);
    expect(plain!.blockedBy).toBeNull();
    expect(plain!.links).toEqual([]);
    expect(parsed.viewers?.length).toBeGreaterThan(0);
  });
});

describe('contrato do ambiente da tarefa (fixture do motor)', () => {
  it('o ambiente pronto traz a branch, a base e os caminhos', () => {
    const { environment } = taskEnvironmentResultSchema.parse(taskEnvironmentStatus);

    expect(environment).toMatchObject({
      state: 'ready',
      branch: 'spock/app-123-corrigir-timeout',
      base: 'main',
      created: false
    });
    expect(environment.worktreePath).toMatch(/\/worktree$/);
    expect(environment.briefPath).toMatch(/pedido-ao-agente\.md$/);
  });

  it('ausente não traz caminho nem base', () => {
    const { environment } = taskEnvironmentResultSchema.parse({
      environment: {
        projectId: 'p-1',
        branch: 'spock/x',
        state: 'absent',
        base: null,
        worktreePath: null,
        briefPath: null,
        created: false,
        preparedAt: null
      }
    });
    expect(environment.worktreePath).toBeNull();
  });
});

describe('contrato da entrega da tarefa (fixture do motor)', () => {
  it('o pull request achado traz estado, checks contados e revisões', () => {
    const parsed = projectTaskDeliverySchema.parse(managementTaskDelivery);

    expect(parsed).toMatchObject({ complete: true, hasPullRequestSource: true, limitations: [] });
    expect(parsed.pullRequests[0]).toMatchObject({
      number: '11',
      state: 'open',
      matchedBy: 'branch',
      headBranch: 'spock/app-123-corrigir-timeout',
      checks: { read: true, total: 2, passed: 1, failed: 0, running: 1 },
      reviews: { approved: 1, changesRequested: 0, pending: 0 }
    });
  });

  it('traz a ponta do PR e a revisão da Qualidade que leu exatamente essa ponta', () => {
    const [pr] = projectTaskDeliverySchema.parse(managementTaskDelivery).pullRequests;

    expect(pr).toMatchObject({
      headSha: 'abc1234',
      review: {
        reviewId: 'rev-00000000000a',
        verdict: 'approved_with_warnings',
        matchesHead: true,
        deliveryDecision: null
      }
    });
    expect(pr?.review?.headCommit.startsWith(pr.headSha ?? '?')).toBe(true);
  });

  it('aceita a resposta de um motor antigo, sem headSha nem revisão', () => {
    const old: Record<string, unknown> = { ...managementTaskDelivery.pullRequests[0] };
    delete old.headSha;
    delete old.review;
    const parsed = projectTaskDeliverySchema.parse({ ...managementTaskDelivery, pullRequests: [old] });

    expect(parsed.pullRequests[0]?.headSha).toBeUndefined();
    expect(parsed.pullRequests[0]?.review).toBeUndefined();
  });

  it('recusa um veredito que o motor não conhece', () => {
    const [pr] = managementTaskDelivery.pullRequests;
    const broken = {
      ...managementTaskDelivery,
      pullRequests: [{ ...pr, review: { ...pr!.review, verdict: 'aprovado' } }]
    };

    expect(projectTaskDeliverySchema.safeParse(broken).success).toBe(false);
  });
});

describe('contrato dos marcos (fixture do motor)', () => {
  it('andamento, prazo, situação e previsão de cada marco, com o que está sem marco', () => {
    const parsed = projectMilestonesSchema.parse(managementMilestones);
    const v1 = parsed.milestones.find((milestone) => milestone.name === 'v1.0');
    expect(v1).toMatchObject({
      kind: 'issues',
      dueDate: '2026-12-12',
      items: 10,
      delivered: 4,
      open: 6,
      outlook: 'on_track'
    });
    expect(v1?.forecast.scenarios.map((scenario) => scenario.by)).toEqual(['2026-12-03', '2026-12-03', '2026-12-03']);
    expect(parsed.milestones.find((milestone) => milestone.name === 'v2.0')).toMatchObject({
      dueDate: null,
      outlook: 'no_due_date'
    });
    expect(parsed.unassigned).toEqual([{ kind: 'issues', items: 21, open: 1 }]);
    expect(parsed.assumptions.length).toBeGreaterThan(0);
  });
});

describe('contrato do histórico de riscos (fixture do motor)', () => {
  it('a trajetória de cada risco, do que está ativo ao já resolvido', () => {
    const parsed = projectRiskHistorySchema.parse(managementRiskHistory);
    expect(parsed.snapshots).toBe(3);
    expect(parsed.trails.map((trail) => [trail.id, trail.active])).toEqual([
      ['blocked', true],
      ['stalled-wip', true],
      ['overdue', false],
      ['scope-growth:issues', false]
    ]);
    const blocked = parsed.trails.find((trail) => trail.id === 'blocked');
    expect(blocked?.changes.map((change) => change.kind)).toEqual(['observed', 'raised', 'lowered']);
    expect(parsed.basis).toContain('antes do primeiro registro');
  });
});

describe('contrato das decisões gerenciais (fixtures do motor)', () => {
  it('o registro devolve a decisão completa com os fatos do dia e se houve redação', () => {
    const parsed = decisionRecordResultSchema.parse(decisionRecord);
    expect(parsed.redacted).toBe(false);
    expect(parsed.decision).toMatchObject({ title: 'Adiar a release', rationale: 'Três itens bloqueados.' });
    expect(parsed.decision.facts.map((fact) => fact.id)).toEqual(['flow.issues.items', 'risk.overdue']);
    expect(parsed.decision.runs.map((run) => run.runId)).toEqual(['run-1', 'run-2']);
  });

  it('a lista traz a contagem de fatos e não os fatos', () => {
    const parsed = decisionListSchema.parse(decisionList);
    expect(parsed.decisions[0]).toMatchObject({ factCount: 2 });
    expect(JSON.stringify(decisionList)).not.toContain('"facts"');
  });

  it('abrir uma decisão devolve os fatos e o que ficou de fora', () => {
    const parsed = decisionGetSchema.parse(decisionGet);
    expect(parsed.decision.facts).toHaveLength(2);
    expect(parsed.decision.withheld).toEqual(['Nenhum código é enviado.']);
  });
});

describe('contrato da decisão do destino da modernização (fixtures do motor)', () => {
  it('a leitura traz a decisão que vale, as substituídas e o que a pessoa pode escolher', () => {
    const { destination } = modernizationDestinationSchema.parse(destinationFixture);
    expect(destination.current).toMatchObject({ id: 'dec-000000000002', supersedes: 'dec-000000000001' });
    expect(destination.current?.destination.versions.map((version) => `${version.name} ${version.cycle}`)).toEqual([
      'Next.js 16',
      'Node.js 26',
      'Flutter 3.35'
    ]);
    expect(destination.previous.map((entry) => [entry.id, entry.supersededBy])).toEqual([
      ['dec-000000000001', 'dec-000000000002']
    ]);
    expect(destination.previousTotal).toBe(1);
    expect(destination.options.technologies.map((technology) => technology.id)).toEqual(['dotnet', 'node', 'nextjs']);
    expect(destination.options.projects).toEqual([{ projectId: 'p-000000000002', name: 'Loja Web' }]);
  });

  it('o suporte vem do catálogo; fora dele os campos são nulos, não um palpite', () => {
    const { destination } = modernizationDestinationSchema.parse(destinationFixture);
    const [, node, flutter] = destination.current!.destination.versions;
    expect(node).toMatchObject({ catalog: 'listed', channel: 'lts', status: 'active', eol: '2029-04-30' });
    expect(flutter).toMatchObject({
      catalog: 'technology-unknown',
      technologyId: null,
      channel: null,
      status: null,
      eol: null,
      recommended: null
    });
    expect(destination.previous[0]!.destination).toMatchObject({
      constraints: { database: 'PostgreSQL 16 gerenciado', hosting: null, pipeline: 'GitHub Actions' },
      discarded: [{ option: 'Angular 22', reason: 'Ninguém da equipe conhece.' }],
      project: { projectId: 'p-000000000002', name: 'Loja Web' }
    });
  });

  it('o registro devolve o estado novo, o id da decisão criada e se houve redação', () => {
    const parsed = modernizationDestinationRecordSchema.parse(destinationRecord);
    expect(parsed.decisionId).toBe(parsed.destination.current?.id);
    expect(parsed.redacted).toBe(false);
  });

  it('na lista de decisões o destino sai estruturado, com quem substitui quem', () => {
    const { decisions } = decisionListSchema.parse(destinationDecisions);
    expect(
      decisions.map((decision) => [decision.origin, decision.supersedes ?? null, decision.supersededBy ?? null])
    ).toEqual([
      ['destination', 'dec-000000000001', null],
      ['destination', null, 'dec-000000000002']
    ]);
    expect(decisions.every((decision) => decision.destination != null)).toBe(true);
  });

  it('a decisão comum segue lida, com os campos do destino nulos', () => {
    const { decisions } = decisionListSchema.parse(decisionList);
    expect(decisions[0]).toMatchObject({ destination: null, supersedes: null, supersededBy: null });
    expect(decisionGetSchema.parse(decisionGet).decision).toMatchObject({ destination: null, supersedes: null });
  });
});

describe('contrato dos estados de paridade do par (fixtures do motor)', () => {
  it('a leitura traz o estado de cada capacidade do legado com a evidência e a validação ao lado', () => {
    const { parity, declarations } = modernizationParitySchema.parse(parityFixture);
    expect(declarations).toEqual([]);
    expect(parity.items.map((item) => [item.capability.route, item.state, item.validation])).toEqual([
      ['/entrar', 'implemented', 'not_validated'],
      ['/pedidos', 'implemented', 'not_validated'],
      ['/clientes', 'needs_human_validation', null],
      ['/relatorios', 'needs_human_validation', null]
    ]);
    const [first] = parity.items;
    expect(first!.sustainedBy).toBe('contract');
    expect(first!.counterparts[0]).toMatchObject({ role: 'sustains', kind: 'matched', verdict: null });
    expect(first!.counterparts[0]!.for.map((evidence) => evidence.finding)).toContain('calls_same');
    expect(parity.blindSpots.map((spot) => spot.kind)).toContain('behavior_not_observed');
  });

  it('o resumo conta por estado, por evidência e por classe, sem total migrado nem percentual', () => {
    const { parity } = modernizationParitySchema.parse(parityFixture);
    const summary = parity.summary!;
    expect(summary.byState.map((count) => count.state)).toEqual([...PARITY_STATES]);
    expect(summary.byState.reduce((total, count) => total + count.total, 0)).toBe(summary.capabilities);
    expect(summary.byEvidence.reduce((total, count) => total + count.count, 0)).toBe(summary.capabilities);
    expect(summary.byConfidence.reduce((total, count) => total + count.count, 0)).toBe(summary.capabilities);
    expect(summary.byState.every((count) => count.validated === 0)).toBe(true);
    expect(Object.keys(summary).sort()).toEqual([
      'byConfidence',
      'byEvidence',
      'byState',
      'capabilities',
      'contested',
      'declarations',
      'modernOnly'
    ]);
  });

  it('a declaração devolve os estados, o id criado e a lista em que a substituída aponta para a nova', () => {
    const parsed = modernizationParityDeclareSchema.parse(parityDeclareFixture);
    expect(parsed.declarationId).toBe(parsed.declarations[0]!.id);
    expect(parsed.redacted).toBe(false);
    expect(parsed.declarations.map((item) => [item.verdict, item.author, item.inForce, item.supersededBy])).toEqual([
      ['replaced', 'person', true, null],
      ['confirm', 'person', true, null],
      ['refuse', 'person', false, 'pdc-000000000002']
    ]);
    expect(parsed.declarations[0]!.reason).toBe('O relatório virou painel no produto novo.');
    expect(parsed.declarations[1]!.supersedes).toBe('pdc-000000000001');
    expect(parsed.parity.declarations.map((item) => item.id)).toEqual(['pdc-000000000002', 'pdc-000000000003']);
  });

  it('estado fora dos nove e veredicto fora dos quatro são desvio de contrato', () => {
    const tenth = structuredClone(parityFixture) as { parity: { items: { state: string }[] } };
    tenth.parity.items[0]!.state = 'implemented_not_validated';
    const verdict = structuredClone(parityDeclareFixture) as { declarations: { verdict: string }[] };
    verdict.declarations[0]!.verdict = 'validated';
    expect(modernizationParitySchema.safeParse(tenth).success).toBe(false);
    expect(modernizationParityDeclareSchema.safeParse(verdict).success).toBe(false);
  });
});

describe('contrato do par de modernização (fixtures do motor)', () => {
  it('a lista traz os pares com o papel de cada projeto e os projetos autorizados só com id e nome', () => {
    const { pairs, projects } = modernizationPairListSchema.parse(pairsFixture);
    expect(pairs).toHaveLength(1);
    expect(pairs[0]).toMatchObject({
      id: 'pair-000000000001',
      legacy: { projectId: 'p-000000000001', displayName: 'Loja Legada', authorized: true },
      modern: { projectId: 'p-000000000002', displayName: 'Loja Web', authorized: true }
    });
    expect(projects.map((project) => Object.keys(project))).toEqual(projects.map(() => ['projectId', 'displayName']));
    expect(projects.map((project) => project.displayName)).toEqual(['Loja Legada', 'Loja Web', 'Portal']);
  });

  it('criar devolve o par e remover diz se o espaço de comparação foi apagado', () => {
    expect(modernizationPairCreateSchema.parse(pairCreateFixture).pair.id).toBe('pair-000000000001');
    expect(modernizationPairRemoveSchema.parse(pairRemoveFixture).removal).toEqual({
      pairId: 'pair-000000000001',
      spaceDropped: true,
      limitations: []
    });
  });
});

describe('contrato do relatório do período (fixture do motor)', () => {
  it('junta indicadores, previsão, riscos, marcos, decisões e execuções do mesmo período', () => {
    const parsed = projectReportSchema.parse(managementReport);
    expect(parsed.weeks).toBe(4);
    expect(parsed.metrics.periodWeeks).toBe(4);
    expect(parsed.decisions.map((decision) => decision.title)).toEqual(['Adiar a release']);
    expect(parsed.runs.map((run) => `${run.kind}/${run.state}=${run.count}`)).toEqual([
      'apply/completed=1',
      'workflow/failed=1'
    ]);
    expect(parsed.basis).toContain('nenhum texto foi escrito por modelo de linguagem');
  });
});

describe('contrato do catálogo do Harness (fixture do motor)', () => {
  it('uma ficha por componente, com o estado de cada um no projeto', () => {
    const parsed = harnessCatalogSchema.parse(engineeringCatalog);
    expect(parsed.applied).toBe(true);
    expect(parsed.entries).toHaveLength(39);
    const byId = new Map(parsed.entries.map((entry) => [entry.sheet.id, entry]));
    // C2: o bloco no CLAUDE.md entra sempre; o MCP e os hooks de sessão e por prompt só com o lançador spock, ausente no projeto da fixture.
    expect(byId.get('mariliz.ide.claude-bootstrap')).toMatchObject({ presence: 'applied', state: 'intact' });
    expect(byId.get('mariliz.ide.mcp')).toMatchObject({ presence: 'not_applied', state: null });
    expect(byId.get('mariliz.hook.session')).toMatchObject({ presence: 'not_applied', state: null });
    expect(byId.get('mariliz.hook.prompt')).toMatchObject({ presence: 'not_applied', state: null });
    expect(byId.get('mariliz.hook.stop')).toMatchObject({ presence: 'not_applied', state: null });
    // C3: as peças do Codex e do Cursor só entram com eles entre os ambientes; o projeto da fixture é só de Claude Code.
    expect(byId.get('mariliz.ide.codex-bootstrap')).toMatchObject({ presence: 'not_applied', state: null });
    expect(byId.get('mariliz.ide.cursor-rule')).toMatchObject({ presence: 'not_applied', state: null });
    expect(byId.get('mariliz.skill.agents-harness-contract')).toMatchObject({ presence: 'not_applied', state: null });
    expect(byId.get('mariliz.agent.verifier')).toMatchObject({ presence: 'excluded', state: 'intact' });
    expect(byId.get('mariliz.rule.stack-javascript')).toMatchObject({ presence: 'not_applied', state: null });
    expect(byId.get('mariliz.rule.architecture')).toMatchObject({ presence: 'not_applied', state: null });
    expect(byId.get('mariliz.agent.code-reviewer')?.sheet.tools.map((tool) => tool.name)).toEqual([
      'Read',
      'Grep',
      'Glob',
      'Bash',
      'mcp__spock__spock_review_changes',
      'mcp__spock__spock_git_changes',
      'mcp__spock__spock_search_project',
      'mcp__spock__spock_decisions',
      'mcp__spock__spock_project_briefing'
    ]);
  });

  it('nenhuma ficha tem campo vazio', () => {
    const parsed = harnessCatalogSchema.parse(engineeringCatalog);
    for (const { sheet } of parsed.entries) {
      expect(sheet.whatItDoes).not.toBe('');
      expect(sheet.whenItActs).not.toBe('');
      expect(sheet.reads.length).toBeGreaterThan(0);
      expect(sheet.canChange.length).toBeGreaterThan(0);
      expect(sheet.files.length).toBeGreaterThan(0);
    }
  });
});

describe('contrato do inventário de MCP (fixture do motor)', () => {
  it('cada servidor traz o transporte, o que roda e as variáveis, com o estado da credencial', () => {
    const parsed = mcpInventorySchema.parse(engineeringMcp);
    expect(parsed).toMatchObject({ present: true, readable: true });
    const github = parsed.servers.find((server) => server.name === 'github');
    expect(github).toMatchObject({ transport: 'stdio', runs: 'npx' });
    expect(github?.literalSecrets.map((secret) => secret.where)).toEqual(['env.GITHUB_TOKEN']);
    expect(parsed.servers.find((server) => server.name === 'docs')).toMatchObject({
      transport: 'http',
      runs: 'mcp.exemplo.com',
      literalSecrets: []
    });
  });

  it('a resposta não carrega valor de credencial', () => {
    expect(JSON.stringify(engineeringMcp)).not.toMatch(/ghp_|Bearer /);
  });
});

describe('contrato da política dos agentes (fixture do motor)', () => {
  it('traz o hook, o que ele vigia, as regras com a decisão e os limites', () => {
    const parsed = agentPolicySchema.parse(engineeringPolicy);
    expect(parsed.script).toBe('.claude/hooks/spock-policy.py');
    expect(parsed.watches).toContain('rodar comandos no terminal');
    expect(parsed.limits.length).toBeGreaterThan(0);
    const count = (decision: string) => parsed.rules.filter((rule) => rule.decision === decision).length;
    expect([count('deny'), count('ask'), count('allow')]).toEqual([14, 5, 3]);
    expect(parsed.rules.every((rule) => ['command', 'write'].includes(rule.scope))).toBe(true);
  });

  it('nenhuma regra tem texto vazio', () => {
    expect(agentPolicySchema.parse(engineeringPolicy).rules.every((rule) => rule.plain.length > 0)).toBe(true);
  });
});

describe('contrato do cofre no catálogo de integrações (fixture do motor)', () => {
  it('o catálogo diz se há cofre, como ele se chama e, sem cofre, o que falta', () => {
    const parsed = integrationCatalogSchema.parse(integrationCatalog);
    expect(parsed.vaultAvailable).toBe(true);
    expect(parsed.vaultName.length).toBeGreaterThan(0);
    expect(parsed.vaultHint).toBeNull();
    expect(
      integrationCatalogSchema.parse({
        ...integrationCatalog,
        vaultAvailable: false,
        vaultHint: 'Instale o libsecret-tools.'
      }).vaultHint
    ).toBe('Instale o libsecret-tools.');
  });
});

describe('contrato do resumo por conexão (fixture do motor)', () => {
  it('cada conexão traz o impacto e os projetos que a usam, com o recorte e a política', () => {
    const parsed = connectionReachListSchema.parse(integrationReach);
    // O GitHub declara que escreve (EP-12: só quando a pessoa confirma cada ação); o Jira segue só leitura.
    expect(parsed.connections.map((entry) => entry.impact)).toEqual(['write', 'read']);
    const used = parsed.connections[0]!;
    expect(used.projects).toHaveLength(1);
    expect(used.projects[0]).toMatchObject({ resource: 'acme/app', feedsKnowledge: false, ide: 'summary' });
    expect(used.projects[0]!.dataKinds.map((kind) => kind.label)).toEqual(['Issues', 'Pull requests']);
    expect(parsed.connections[1]!.projects).toEqual([]);
  });

  it('todo conector do catálogo declara o impacto e a fixture não carrega credencial nem caminho', () => {
    expect(integrationCatalogSchema.parse(integrationCatalog).connectors.map((connector) => connector.impact)).toEqual([
      'write',
      'read'
    ]);
    expect(JSON.stringify(integrationReach)).not.toMatch(/ghp_|[A-Z]:\\|\/Users\//);
  });
});

describe('contrato da conexão do modelo (fixtures do motor)', () => {
  const providerOf = (parsed: ReturnType<typeof modelConnectionSchema.parse>, id: string) =>
    parsed.providers.find((provider) => provider.id === id)!;

  it('o estado conectado diz o provedor padrão, o modelo, onde a chave está e quando foi conferida', () => {
    const parsed = modelConnectionSchema.parse(modelConnection);
    const openai = providerOf(parsed, 'openai');
    expect(parsed).toMatchObject({ configured: true, provider: 'openai' });
    expect(openai).toMatchObject({
      name: 'OpenAI',
      configured: true,
      isDefault: true,
      status: 'connected',
      protection: 'file',
      lastError: null
    });
    expect(openai.model).not.toBe('');
    expect(openai.checkedAt).not.toBeNull();
    expect(parsed.providers.map((provider) => provider.id)).toEqual(['openai', 'anthropic', 'google', 'compatible']);
    expect(parsed.providers.every((provider) => provider.model.length > 0)).toBe(true);
  });

  it('um provedor sem chave diz "none" e não traz proteção nem conferência', () => {
    const parsed = modelConnectionSchema.parse(modelConnection);
    const without = parsed.providers.filter((provider) => !provider.configured);
    expect(without.map((provider) => provider.id)).toEqual(['anthropic', 'google', 'compatible']);
    expect(without.every((provider) => provider.status === 'none' && provider.protection === null)).toBe(true);
    expect(without.every((provider) => !provider.isDefault && provider.checkedAt === null)).toBe(true);
  });

  it('o estado com erro traz o código e o motivo da recusa, no provedor que recusou', () => {
    const parsed = modelConnectionSchema.parse(modelConnectionError);
    const refused = providerOf(parsed, parsed.provider);
    expect(refused.status).toBe('error');
    expect(refused.lastError).toMatchObject({ code: 'MODEL_AUTH_FAILED' });
    expect(refused.lastError?.message).not.toBe('');
  });

  it('cada finalidade diz o provedor e o modelo de hoje, e sem escolha é o padrão do provedor padrão', () => {
    const parsed = modelConnectionSchema.parse(modelConnection);
    const fallback = providerOf(parsed, parsed.provider);
    expect(parsed.purposes.map((purpose) => purpose.id)).toEqual([
      'assistant',
      'judge',
      'workflow',
      'boot',
      'conversation'
    ]);
    expect(
      parsed.purposes.every(
        (purpose) => purpose.isDefault && purpose.model === fallback.model && purpose.provider === fallback.id
      )
    ).toBe(true);
    expect(parsed.purposes.every((purpose) => purpose.label.length > 0 && purpose.description.length > 0)).toBe(true);
    expect(fallback.models.map((option) => option.id)).toContain(fallback.model);
  });

  it('uma escolha aparece só na finalidade escolhida e é um modelo que o provedor dela oferece', () => {
    const parsed = modelConnectionSchema.parse(modelConnectionPurposes);
    const judge = parsed.purposes.find((purpose) => purpose.id === 'judge')!;
    expect(judge).toMatchObject({ model: 'claude-opus-5-5', provider: 'anthropic', isDefault: false });
    expect(parsed.purposes.filter((purpose) => purpose.isDefault).map((purpose) => purpose.id)).toEqual([
      'assistant',
      'workflow',
      'boot',
      'conversation'
    ]);
    expect(providerOf(parsed, judge.provider).models.map((option) => option.id)).toContain(judge.model);
  });

  it('com vários provedores, cada um tem o seu estado e as finalidades podem ser de provedores diferentes', () => {
    const parsed = modelConnectionSchema.parse(modelConnectionMulti);
    expect(parsed.providers.filter((provider) => provider.configured).map((provider) => provider.id)).toEqual([
      'openai',
      'anthropic'
    ]);
    expect(providerOf(parsed, 'openai')).toMatchObject({ isDefault: true, status: 'connected' });
    expect(providerOf(parsed, 'anthropic')).toMatchObject({ isDefault: false, status: 'error' });
    expect(providerOf(parsed, 'anthropic').lastError).toMatchObject({ code: 'MODEL_AUTH_FAILED' });
    expect(new Set(parsed.purposes.map((purpose) => purpose.provider))).toEqual(new Set(['openai', 'anthropic']));
  });

  it('nenhuma resposta carrega a chave nem endereço', () => {
    const all = [modelConnection, modelConnectionError, modelConnectionPurposes, modelConnectionMulti];
    expect(JSON.stringify(all)).not.toMatch(/sk-/);
    expect(JSON.stringify(all)).not.toMatch(/https:/);
  });
});
describe('contrato das fontes externas do conhecimento (fixture do motor)', () => {
  it('cada fonte diz se está autorizada e quantos itens dela entram no índice', () => {
    const { external } = {
      external: projectKnowledgeSchema.shape.external.parse(engineeringKnowledgeExternal.external)
    };
    expect(external.map((source) => source.authorized)).toEqual([true, false]);
    expect(external[0]).toMatchObject({
      providerName: 'GitHub',
      resourceName: 'acme/app',
      items: 1,
      documents: 1,
      withheld: 0
    });
    expect(external[1]).toMatchObject({ items: 1, documents: 0 });
    expect(new Set(external.map((source) => source.integrationId)).size).toBe(2);
  });

  it('uma fonte não autorizada nunca tem documento no índice', () => {
    const { external } = {
      external: projectKnowledgeSchema.shape.external.parse(engineeringKnowledgeExternal.external)
    };
    expect(
      external.filter((source) => !source.authorized).every((source) => source.documents === 0 && source.indexed === 0)
    ).toBe(true);
  });

  it('o conhecimento sem fonte externa traz a lista vazia', () => {
    expect(projectKnowledgeSchema.parse(engineeringKnowledge).external).toEqual([]);
  });
});

describe('contrato da linha do tempo do projeto (fixture do motor)', () => {
  it('traz um acontecimento de cada fonte, do mais recente ao mais antigo, e as fontes com a contagem', () => {
    const parsed = projectTimelineSchema.parse(timelineFixture);
    expect([...new Set(parsed.events.map((event) => event.kind))].sort()).toEqual([
      'decision',
      'harness',
      'profile',
      'risk',
      'run',
      'sync'
    ]);
    expect(parsed.events.map((event) => event.at)).toEqual(
      [...parsed.events.map((event) => event.at)].sort().reverse()
    );
    expect(parsed.sources.map((source) => [source.kind, source.count])).toEqual(
      expect.arrayContaining([
        ['risk', 3],
        ['profile', 3],
        ['harness', 1]
      ])
    );
    expect(parsed.sources.every((source) => source.available)).toBe(true);
    expect(parsed.nextBefore).toBeNull();
  });

  it('cada acontecimento tem id único e só execução e decisão têm destino', () => {
    const parsed = projectTimelineSchema.parse(timelineFixture);
    expect(new Set(parsed.events.map((event) => event.id)).size).toBe(parsed.events.length);
    for (const event of parsed.events) {
      expect(['ok', 'attention', 'problem', 'info']).toContain(event.level);
      expect(event.refType === null).toBe(event.refId === null);
      if (event.refType !== null) expect(['run', 'decision']).toContain(event.refType);
    }
  });

  it('o texto não carrega identificador de item nem credencial', () => {
    expect(JSON.stringify(timelineFixture)).not.toMatch(/acme\/app#|ghp_/);
  });
});

describe('contrato do Execution Trace (fixture do motor)', () => {
  const parsed = () => executionTracesSchema.parse(tracesFixture);

  it('traz as sessões da IDE com estado, lacunas, passos e lição, e diz o que não cobre', () => {
    const traces = parsed();
    expect(traces.schema).toBe('spock.trace.v1');
    expect(traces.traces).toHaveLength(2);
    expect(traces.traces.map((trace) => trace.state)).toEqual(['delivered', 'open']);
    expect(traces.traces[0]!.gaps).toEqual(['overlapping_connections']);
    expect(traces.traces[0]!.plan).toEqual({
      planned: ['context', 'tests', 'review', 'delivery'],
      required: ['review'],
      done: ['context', 'review', 'delivery']
    });
    expect(traces.traces[0]!.lesson).toEqual({ signal: 'root_cause_fix', proposed: 1 });
    expect(traces.notCovered).toContain('tests_not_observed');
    expect(traces.sources.map((source) => source.kind)).toContain('knowledge');
  });

  it('uma sessão sem pedido de tarefa traz tarefa e plano nulos, nunca um plano vazio inventado', () => {
    const [, open] = parsed().traces;
    expect(open!.task).toBeNull();
    expect(open!.plan).toBeNull();
    expect(open!.steps).toHaveLength(1);
  });

  it('cada passo tem id único e diz como foi ligado à sessão', () => {
    for (const trace of parsed().traces) {
      expect(new Set(trace.steps.map((step) => step.id)).size).toBe(trace.steps.length);
      for (const step of trace.steps) expect(['exact', 'window']).toContain(step.link);
    }
  });

  it('as lições do projeto trazem as contagens e só id, tipo, estado e datas das aprovadas', () => {
    const { lessons } = parsed();
    expect(lessons).toMatchObject({
      limit: 20,
      proposed: 1,
      waiting: 0,
      approved: 1,
      rejected: 0,
      reappearedApproved: 1
    });
    expect(Object.keys(lessons!.entries[0]!).sort()).toEqual(
      ['approvedAt', 'entryId', 'kind', 'lastReappearedAt', 'reappeared', 'state'].sort()
    );
  });

  it('as lições nulas e o reaparecimento nulo ("sem dado") são aceitos, e não viram zero', () => {
    expect(executionTracesSchema.parse({ ...tracesFixture, lessons: null }).lessons).toBeNull();
    const semDado = executionTracesSchema.parse({
      ...tracesFixture,
      lessons: { ...tracesFixture.lessons, reappearedApproved: null }
    });
    expect(semDado.lessons!.reappearedApproved).toBeNull();
  });

  it('recusa uma resposta sem a lição da sessão', () => {
    const [first, ...rest] = tracesFixture.traces;
    const withoutLesson = Object.fromEntries(Object.entries(first!).filter(([key]) => key !== 'lesson'));
    expect(executionTracesSchema.safeParse({ ...tracesFixture, traces: [withoutLesson, ...rest] }).success).toBe(false);
  });

  it('o texto não carrega caminho local nem credencial', () => {
    expect(JSON.stringify(tracesFixture)).not.toMatch(/[A-Za-z]:\\|ghp_|sk-/);
  });
});

describe('contrato do resultado de um agente (fixture do motor)', () => {
  it('traz a ferramenta, o código de saída e a resposta', () => {
    expect(agentRunResultSchema.parse(agentResultFixture)).toEqual({
      kind: 'agent',
      tool: 'claude-code',
      toolName: 'Claude Code',
      exitCode: 0,
      error: null,
      answer: 'Resposta do agente.'
    });
  });
});

describe('contrato da ideia ao projeto (fixtures do motor)', () => {
  it('a etapa traz o que o modelo escreveu e cada verificação do motor', () => {
    const parsed = ideaDraftSchema.parse(ideaDraftFixture);

    expect(parsed).toMatchObject({ stage: 'specification', valid: true, attempts: 1 });
    expect(parsed.checks.map((check) => check.id)).toEqual([
      'shape',
      'ids',
      'shall',
      'priority',
      'nonfunctional',
      'secrets'
    ]);
    expect(ideaSpecificationView.parse(parsed.artifact).requirements.map((item) => item.id)).toEqual([
      'REQ-01',
      'REQ-02',
      'REQ-03'
    ]);
  });

  it('o projeto pela sessão traz as três etapas, cada uma com as verificações do motor', () => {
    const { design } = projectDesignSchema.parse(ideaDesignFixture);

    expect(design).toMatchObject({ path: '.spock/project-design.json', found: true, valid: false });
    expect(design.stages.map((stage) => [stage.stage, stage.valid])).toEqual([
      ['specification', true],
      ['architecture', false],
      ['backlog', true]
    ]);
    const architecture = design.stages[1]!;
    expect(architecture.checks.filter((check) => !check.passed).map((check) => [check.id, check.detail])).toEqual([
      ['consistent', 'backend: os fatores citados favorecem .NET, não outra; ajuste a opção ou escreva a exceção']
    ]);
    const view = ideaArchitectureView.parse(architecture.artifact);
    expect(view.stack[0]).toMatchObject({ question: '10.4', option: 'outra', factors: ['F1', 'F2'] });
    expect(view.factors[0]).toMatchObject({ id: 'F1', criterion: '10.4-conhecimento-da-equipe', favors: '.NET' });
  });

  // A análise do formato da interface vem do motor na arquitetura e no backlog; a tela só lê.
  it('a análise do formato da interface traz o tipo, a navegação, o padrão por recurso e as perguntas em aberto', () => {
    const { design } = projectDesignSchema.parse(ideaDesignFixture);
    const analysis = ideaArchitectureView.parse(design.stages[1]!.artifact).interfaceAnalysis!;

    expect(analysis).toMatchObject({
      origin: 'recommended',
      kind: 'spa',
      navigation: { kind: 'top-bar', mobileDrawer: false }
    });
    expect(analysis.resources.map((resource) => [resource.name, resource.create, resource.assumed])).toEqual([
      ['Pedido', 'drawer', true]
    ]);
    expect(analysis.questions.map((question) => question.id)).toEqual(['auth', 'fields']);
    expect(ideaBacklogView.parse(design.stages[2]!.artifact).interfaceAnalysis?.signals.resources).toBe(1);
    expect(
      ideaArchitectureView.parse({ style: 'x', summary: 'y', interfaceAnalysis: 'quebrado' }).interfaceAnalysis
    ).toBeUndefined();
  });

  it('a criação do projeto traz versões com motivo e fonte, os passos e a conferência dos arquivos', () => {
    const { scaffold } = projectScaffoldSchema.parse(scaffoldFixture);

    expect(scaffold.plan.technologies.map((technology) => [technology.id, technology.version])).toEqual([
      ['dotnet', '10.0.15'],
      ['node', '26.13.1'],
      ['react', '19.3.1'],
      ['vite', '8.3.8'],
      ['axios', '1.21.1'],
      ['zod', '4.6.7'],
      ['tanstack-query', '5.108.4'],
      ['vitest', '5.1.2'],
      ['jsdom', '31.3.0'],
      ['testing-library-react', '16.3.3'],
      ['testing-library-dom', '10.4.2'],
      ['testing-library-jest-dom', '8.0.0']
    ]);
    expect(scaffold.plan.steps.map((step) => step.id)).toEqual([
      'G1',
      'B1',
      'B2',
      'B3',
      'B4',
      'B5',
      'B6',
      'B7',
      'B8',
      'F1',
      'F2',
      'F3',
      'F4',
      'F5',
      'F6',
      'F7',
      'F8',
      'H1',
      'H2',
      'H3',
      'H4',
      'H5',
      'H6',
      'H7',
      'H8',
      'H9',
      'H10',
      'H11',
      'H12',
      'H13',
      'H14',
      'H15',
      'H16',
      'H17',
      'H18',
      'H19',
      'H20',
      'H21',
      'T1',
      'T2',
      'T3',
      'T4',
      'T5',
      'S1',
      'K1',
      'K2',
      'K3',
      'K4',
      'K5',
      'K6',
      'K7',
      'K8',
      'K9',
      'K10',
      'K11',
      'K12',
      'K13',
      'K14',
      'K15',
      'K16',
      'K17',
      'K18',
      'K19',
      'K20',
      'K21',
      'K22',
      'K23',
      'K24',
      'K25',
      'K26',
      'F8b',
      'F9',
      'F10',
      'F11',
      'D1',
      'R1'
    ]);
    expect(scaffold.plan.steps.find((step) => step.id === 'H2')).toMatchObject({
      file: 'src/shared/api/http.ts',
      part: 'camada HTTP'
    });
    expect(scaffold.plan.scope).toBeNull();
    expect(scaffold.plan.frontendDirectory).toBe('frontend');
    expect(scaffold.checks.filter((check) => check.passed).map((check) => check.id)).toEqual(['node']);
    expect(scaffold.done).toBe(false);
  });

  it('o plano grava só os três documentos em .spock/arquitetura', () => {
    expect(ideaPlanSchema.parse(ideaPlanFixture).changes.map((change) => change.path)).toEqual([
      '.spock/arquitetura/especificacao.md',
      '.spock/arquitetura/arquitetura.md',
      '.spock/arquitetura/backlog.md'
    ]);
  });

  it('o escopo lê tanto o JSON sem campos vazios (arquivo do agente) quanto o do plano, com null', () => {
    const fromFile = projectScopeSchema.parse({
      create: 'frontend',
      existingApi: { kind: 'openapi', location: 'https://api-pedidos.exemplo.com/swagger/v1/swagger.json' },
      repository: { where: 'local' }
    });
    const fromPlan = projectScopeSchema.parse({
      create: 'both',
      existingApi: null,
      repository: { where: 'existing-remote', url: 'https://github.com/loja-nova/painel.git' },
      visualReference: null
    });

    expect(fromFile.existingApi?.location).toContain('swagger');
    expect(
      projectScopeSchema.parse({
        create: 'frontend',
        existingApi: {
          kind: 'openapi',
          location: 'https://api-admin.exemplo.com/swagger.json',
          auth: { kind: 'api-key-header', header: 'X-Admin-Api-Key' }
        },
        repository: { where: 'existing-remote', url: 'https://github.com/loja-nova/painel.git', layout: 'dedicated' }
      })
    ).toMatchObject({ existingApi: { auth: { header: 'X-Admin-Api-Key' } }, repository: { layout: 'dedicated' } });
    expect(fromPlan.repository?.url).toBe('https://github.com/loja-nova/painel.git');
    expect(() => projectScopeSchema.parse({ create: 'tudo' })).toThrow();
  });
});

describe('contrato da segurança (fixtures do motor)', () => {
  it('a varredura traz cada tipo de achado e nunca o valor encontrado', () => {
    const parsed = securityReportSchema.parse(securityScanFixture);

    expect(new Set(parsed.findings.map((finding) => finding.kind))).toEqual(
      new Set(['secret', 'unprotected-file', 'ai-permission'])
    );
    expect(parsed.findings.find((finding) => finding.kind === 'secret')).toMatchObject({
      path: 'src/config.ts',
      line: 2
    });
    expect(JSON.stringify(securityScanFixture)).not.toMatch(/ghp_/);
  });

  it('o plano traz a diferença de cada arquivo e os achados que corrige', () => {
    const parsed = securityPlanSchema.parse(securityPlanFixture);
    const ids = new Set(securityReportSchema.parse(securityScanFixture).findings.map((finding) => finding.id));

    expect(parsed.changes.map((change) => change.path)).toEqual(['.gitignore', '.claude/settings.json']);
    expect(parsed.findingIds.every((id) => ids.has(id))).toBe(true);
    expect(parsed.findingIds.length + parsed.manual).toBe(ids.size);
  });
});

describe('contrato da revisão de contexto (fixture do motor)', () => {
  it('traz tokens por etapa e por trecho, o orçamento e o que ficou de fora, sem texto do projeto', () => {
    const parsed = contextReviewSchema.parse(contextReviewFixture);

    expect(parsed.calls.map((call) => call.agentId)).toEqual(['planning', 'architecture']);
    expect(parsed.calls[0]?.sections.reduce((total, section) => total + section.tokens, 0)).toBe(
      parsed.calls[0]?.inputTokens
    );
    expect(parsed.plannedTokens).toBe(
      parsed.calls.reduce((total, call) => total + call.inputTokens + call.outputTokens, 0)
    );
    expect(parsed.leftOut).toMatchObject({ cutBySize: 1, truncated: 1, pending: 1 });
    expect(JSON.stringify(contextReviewFixture)).not.toMatch(/TEXTO-DO-PROJETO/);
  });
});

describe('contrato do diagnóstico de IDE (golden do motor)', () => {
  it('a resposta que o motor gera passa pelo schema da tela, com as três IDEs na ordem', () => {
    const { diagnostics } = ideDiagnosticsResponseSchema.parse(ideDiagnosticsGolden);

    expect(diagnostics.ides.map((ide) => ide.id)).toEqual(['claude-code', 'cursor', 'codex']);
    expect(diagnostics.ides[0]?.contextState).toBe('stale');
    expect(diagnostics.ides[0]?.denials.byCode.map((entry) => entry.code)).toEqual([
      'POLICY_DENIED',
      'PROJECT_NOT_FOUND'
    ]);
  });
});

describe('contrato do recorte da tarefa (golden do motor)', () => {
  it('a resposta que o motor gera passa pelo schema e traz distância, força, testes à parte, corte, stale e pontos cegos', () => {
    const parsed = taskContextSchema.parse(contextTaskGolden);

    expect(parsed.impactChecked).toBe(true);
    expect(parsed.impactDepth).toBe(2);
    expect(parsed.dependents.every((item) => item.kind !== 'tests')).toBe(true);
    expect(parsed.tests.every((item) => item.kind === 'tests')).toBe(true);
    expect(parsed.dependents.map((item) => item.strength)).toEqual(expect.arrayContaining(['probable']));
    expect(parsed.dependents[0]?.distance).toBe(1);
    expect(parsed.cut).toEqual({ omitted: 0, dependents: 0, tests: 0 });
    expect(parsed.stale).toEqual({ checked: true, files: [] });
    expect(parsed.blindSpots?.length).toBeGreaterThan(0);
  });

  it('quem lia a versão antiga continua lendo: sem os campos novos o recorte passa e eles ficam ausentes', () => {
    // O motor de antes não mandava estes campos: tira-os de uma cópia da resposta de agora.
    const legacy = structuredClone(contextTaskGolden) as Record<string, unknown> & {
      dependents: Record<string, unknown>[];
      tests: Record<string, unknown>[];
    };
    for (const key of ['impactDepth', 'cut', 'stale', 'blindSpots']) delete legacy[key];
    for (const item of [...legacy.dependents, ...legacy.tests]) {
      delete item.distance;
      delete item.strength;
    }

    const parsed = taskContextSchema.parse(legacy);

    expect(parsed.dependents[0]).toEqual({
      path: 'src/Loja/Pedidos/FechamentoDoPedido.cs',
      kind: 'uses',
      line: 7,
      of: 'src/Loja/Frete/CalculadoraDeFrete.cs'
    });
    expect(parsed.blindSpots).toBeUndefined();
  });

  it('uma faixa que esta versão não conhece vale como a mais fraca, e o ponto cego novo do motor chega como texto', () => {
    const parsed = taskContextSchema.parse({
      ...contextTaskGolden,
      dependents: [{ ...contextTaskGolden.dependents[0], strength: 'certain' }],
      blindSpots: [{ kind: 'tipo_novo', detail: 'algo que o mapa não vê', where: null }]
    });

    expect(parsed.dependents[0]?.strength).toBe('possible');
    expect(parsed.blindSpots?.[0]?.kind).toBe('tipo_novo');
  });

  it('nenhum campo do recorte é probabilidade', () => {
    expect(JSON.stringify(contextTaskGolden)).not.toMatch(/"(probability|score|confidence)"/);
  });
});

describe('contrato da ligação com a IDE (fixture do motor)', () => {
  it('traz o executável do motor, o argumento do servidor MCP e as ferramentas fixas do servidor', () => {
    const parsed = ideConnectionSchema.parse(ideConnectionFixture);

    expect(parsed.args).toEqual(['mcp']);
    expect(parsed.projectArgument).toBe('--project');
    expect(parsed.command).toMatch(/mariliz-runtime\.exe$/);
    expect(parsed.tools.map((tool) => tool.name)).toEqual([
      'spock_context_bootstrap',
      'spock_list_projects',
      'spock_project_briefing',
      'spock_decisions',
      'spock_search_project',
      'spock_impact',
      'spock_brain_critical',
      'spock_brain_debt',
      'spock_brain_dependencies',
      'spock_brain_explain',
      'spock_brain_overview',
      'spock_brain_revision',
      'spock_brain_find_rule',
      'spock_brain_knowledge',
      'spock_brain_parity',
      'spock_prompt_brief',
      'spock_architecture_reference',
      'spock_version_check',
      'spock_boot',
      'spock_knowledge_propose',
      'spock_context_deliveries',
      'spock_harness_rules',
      'spock_architecture_state',
      'spock_harness_evals',
      'spock_review_history',
      'spock_assessment_history',
      'spock_security_scan',
      'spock_architecture_assessment_prepare',
      'spock_architecture_assessment_check',
      'spock_assessment_plan_prepare',
      'spock_assessment_plan_check',
      'spock_parity_scenarios_prepare',
      'spock_parity_scenarios_check',
      'spock_modernization_plan_prepare',
      'spock_modernization_plan_check',
      'spock_project_design_prepare',
      'spock_project_design_check',
      'spock_project_scaffold_prepare',
      'spock_project_scaffold_check',
      'spock_design_theme_read',
      'spock_work_item_context',
      'spock_work_items',
      'spock_review_changes',
      'spock_delivery_check',
      'spock_cloud_connections',
      'spock_iac_status',
      'spock_iac_validate',
      'spock_iac_plan_summary',
      'spock_iac_history',
      'spock_iac_drift_summary',
      'spock_iac_state',
      'spock_iac_blueprint_check',
      'spock_iac_architecture_prepare',
      'spock_git_changes',
      'spock_pull_request_status',
      'spock_task_status',
      'spock_task_register',
      'spock_task_progress',
      'spock_run_checks'
    ]);
  });
});

describe('contrato da lista de ferramentas de IA (fixture do motor)', () => {
  it('traz uma entrada por ferramenta, com a versão nula quando ela não a informou', () => {
    const parsed = aiToolListSchema.parse(aiToolsFixture);

    expect(parsed.tools.map((tool) => tool.id)).toEqual(['claude-code', 'cursor', 'codex', 'gemini']);
    expect(parsed.tools.find((tool) => tool.id === 'codex')).toMatchObject({ installed: true, version: null });
    expect(parsed.tools.filter((tool) => tool.harnessSupport).map((tool) => tool.id)).toEqual([
      'claude-code',
      'cursor',
      'codex'
    ]);
  });

  it('não traz o caminho do executável', () => {
    expect(JSON.stringify(aiToolsFixture)).not.toMatch(/[\\/]tools[\\/]|\.cmd|\.exe/);
  });
});

describe('contrato da trilha de auditoria do projeto (fixture do motor)', () => {
  it('traz entradas do arquivo e do diário, da mais recente à mais antiga, e as fontes com a contagem', () => {
    const parsed = projectAuditTrailSchema.parse(auditFixture);
    expect([...new Set(parsed.entries.map((entry) => entry.source))].sort()).toEqual(['audit', 'journal']);
    const instants = parsed.entries.map((entry) => entry.at);
    expect([...instants].sort().reverse()).toEqual(instants);
    expect(parsed.sources.map((source) => source.source).sort()).toEqual(['audit', 'journal']);
    expect(parsed.sources.every((source) => source.available)).toBe(true);
    expect(parsed.nextBefore).toBeNull();
  });

  it('cada entrada tem id único e exatamente uma referência: execução do diário ou linha do arquivo', () => {
    const parsed = projectAuditTrailSchema.parse(auditFixture);
    expect(new Set(parsed.entries.map((entry) => entry.id)).size).toBe(parsed.entries.length);
    for (const entry of parsed.entries) {
      if (entry.source === 'journal') {
        expect(entry.runId).not.toBeNull();
        expect(entry.auditLine).toBeNull();
      } else {
        expect(entry.auditLine).not.toBeNull();
        expect(entry.runId).toBeNull();
      }
    }
  });

  it('a contagem de cada categoria bate com as entradas e toda entrada tem categoria conhecida', () => {
    const parsed = projectAuditTrailSchema.parse(auditFixture);
    const known = new Set(parsed.categories.map((category) => category.id));
    for (const category of parsed.categories) {
      expect(parsed.entries.filter((entry) => entry.category === category.id)).toHaveLength(category.count);
    }
    expect(parsed.entries.every((entry) => known.has(entry.category))).toBe(true);
  });

  it('o texto não carrega credencial, texto de pedido nem identificador de item', () => {
    expect(JSON.stringify(auditFixture)).not.toMatch(/acme\/app#|ghp_|sk-/);
  });
});

describe('contrato da investigação de gestão (fixture do motor)', () => {
  it('traz a resposta conferida, o caminho percorrido e o que limitou a investigação', () => {
    const parsed = projectInvestigationSchema.parse(investigationFixture);
    expect(parsed.path.map((step) => step.id)).toEqual(['frame', 'gather', 'conclude']);
    expect(parsed.rounds).toBe(1);
    expect(parsed.usedModel).toBe(true);
    expect(parsed.limitations.map((item) => item.code)).toEqual(['INVESTIGATION_STOPPED']);
    expect(parsed.runId).toBe(parsed.investigationId);
  });

  it('cada afirmação cita fatos que a própria resposta traz e o caminho só tem ids, nunca texto', () => {
    const parsed = projectInvestigationSchema.parse(investigationFixture);
    const cited = new Set(parsed.answer.evidence.map((fact) => fact.id));
    for (const statement of [...parsed.answer.observed, ...parsed.answer.inferences]) {
      expect(statement.evidence.length).toBeGreaterThan(0);
      for (const id of statement.evidence) expect(cited.has(id)).toBe(true);
    }
    for (const step of parsed.path) for (const id of step.facts) expect(id).toMatch(/^[A-Za-z0-9][A-Za-z0-9._:-]*$/);
  });

  it('não carrega pergunta, credencial nem título de item', () => {
    expect(JSON.stringify(investigationFixture)).not.toMatch(/SEGREDO|ghp_|sk-|Titulo secreto/);
  });
});

describe('contrato do assistente do portfólio (fixtures do motor)', () => {
  it('o pacote traz os projetos escolhidos com alias e os fatos de cada um prefixados por ele', () => {
    const parsed = portfolioEvidenceSchema.parse(portfolioEvidenceFixture);
    expect(parsed.projects.map((project) => project.alias)).toEqual(['p1', 'p2']);
    for (const project of parsed.projects) {
      const own = parsed.facts.filter((fact) => fact.id.startsWith(`${project.alias}.`));
      expect(own).toHaveLength(project.facts);
      expect(own[0]!.id).toBe(`${project.alias}.name`);
    }
    expect(parsed.facts.filter((fact) => fact.id === 'today')).toHaveLength(1);
    expect(new Set(parsed.facts.map((fact) => fact.id)).size).toBe(parsed.facts.length);
  });

  it('a resposta cita só fatos de projetos que ela cobre e o texto não carrega a pergunta nem título de item fechado', () => {
    const parsed = portfolioAnswerSchema.parse(portfolioAnswerFixture);
    const aliases = new Set(parsed.projects.map((project) => `${project.alias}.`));
    for (const fact of parsed.answer.evidence)
      expect([...aliases].some((alias) => fact.id.startsWith(alias))).toBe(true);
    expect(parsed.answer.projectId).toBe('portfolio');
    expect(JSON.stringify([portfolioAnswerFixture, portfolioEvidenceFixture])).not.toMatch(
      /SEGREDO|Titulo secreto|ghp_|sk-/
    );
  });

  it('cloud: catálogo só de leitura, conexões sem credencial e leitura com as colunas da capacidade', () => {
    const catalog = cloudCatalogSchema.parse(cloudCatalogFixture);
    expect(catalog.providers.map((provider) => provider.provider).sort()).toEqual(['aws', 'azure', 'gcp']);
    for (const provider of catalog.providers)
      for (const capability of provider.capabilities) {
        expect(capability.impact).toBe('read');
        expect(capability.id.startsWith(`${provider.provider}.`)).toBe(true);
      }
    const connections = cloudConnectionListSchema.parse(cloudConnectionsFixture);
    expect(connections.connections.map((connection) => connection.status)).toEqual([
      'connected',
      'notAuthenticated',
      'expired'
    ]);
    expect(JSON.stringify(cloudConnectionsFixture)).not.toMatch(/secret|password|accessKey|aws_secret/i);
    expect(cloudLinkListSchema.parse(cloudLinksFixture).links[0]?.agentAccess).toBe(true);
    const read = cloudReadResultSchema.parse(cloudReadFixture).result;
    for (const row of read.rows) expect(row).toHaveLength(read.columns.length);
  });

  it('cloud: o login pelo CLI avisa página e código, e o término traz só estado e texto do Spock', () => {
    expect(cloudLoginSchema.parse(cloudLoginFixture).login.command).toMatch(/^aws sso login /);
    expect(cloudLoginPromptFixture.type).toBe(CLOUD_LOGIN_PROMPT_EVENT);
    const prompt = cloudLoginPromptDataSchema.parse(cloudLoginPromptFixture.data);
    expect(new URL(prompt.url).protocol).toBe('https:');
    expect(prompt.code).toMatch(/^[A-Z0-9]{4}-[A-Z0-9]{4}$/);
    expect(cloudLoginCompletedFixture.type).toBe(CLOUD_LOGIN_COMPLETED_EVENT);
    expect(cloudLoginCompletedDataSchema.parse(cloudLoginCompletedFixture.data)).toMatchObject({ status: 'connected' });
    expect(cloudLoginCompletedDataSchema.parse(cloudLoginFailedFixture.data)).toMatchObject({
      status: 'failed',
      error: 'CLOUD_LOGIN_UNAVAILABLE'
    });
    // O aviso de término nunca leva a página nem o código: só o aviso de prompt os carrega, e só para a tela.
    expect(JSON.stringify([cloudLoginCompletedFixture, cloudLoginFailedFixture])).not.toMatch(
      /https:|ABCD-EFGH|user_code/
    );
  });

  it('iac: estado sem caminho completo e proposta do OpenTofu só da fonte oficial', () => {
    const status = iacRuntimeStatusResultSchema.parse(iacStatusFixture).runtime;
    expect(status.state).toBe('ready');
    for (const installation of status.installations) expect(installation.path.startsWith('~')).toBe(true);
    expect(status.project?.requirements[0]?.constraint).toBe('>= 1.11');
    const offer = iacRuntimeOfferResultSchema.parse(iacOfferFixture).offer;
    expect(status.installations.map((installation) => installation.engine)).toEqual(['openTofu', 'terraform']);
    expect(offer.engine).toBe('openTofu');
    for (const url of [offer.archiveUrl, offer.shasumsUrl, offer.signatureUrl])
      expect(url.startsWith(`https://github.com/opentofu/opentofu/releases/download/v${offer.version}/`)).toBe(true);
    expect(offer.signingKey).toBe('E3E6E43D84CB852EADB0051D0C0AF313E5FD9F80');
  });

  it('iac: ciclo real de validate, plan, aprovação e apply, sem valores de atributo fora dos outputs', () => {
    expect(iacLayoutSchema.parse(iacLayoutFixture).layout.root).toBe('infra');
    const [pending, apply, applied, validation] = iacOperationListSchema.parse(iacOperationsFixture).operations;
    expect(pending?.summary?.delete).toBe(1);
    expect(pending?.appliedBy).toBeNull();
    expect(apply?.kind).toBe('apply');
    expect(apply?.apply?.verified).toBe(true);
    expect(apply?.approval?.planId).toBe(applied?.planId);
    expect(applied?.appliedBy).toBe(apply?.id);
    expect(validation?.validation?.map((folder) => folder.folder)).toEqual(['infra', 'infra/modules/rede']);
    const withoutOutputs = (iacOperationsFixture.operations as Record<string, unknown>[]).map(
      ({ apply: _apply, ...rest }) => rest
    );
    expect(JSON.stringify(withoutOutputs)).not.toMatch(/fila-dev|10\.0\.0\.0/);
  });

  it('iac: state real por raiz, consulta só de endereços e bootstrap no formato do modelo', () => {
    const report = iacStateReportSchema.parse(iacStateFixture).state;
    const [main, bootstrap] = report.roots;
    expect(main).toMatchObject({ folder: 'infra', backend: 's3', mode: 'remote', locking: true, encrypted: true });
    expect(bootstrap).toMatchObject({
      folder: 'infra/bootstrap',
      mode: 'localInProject',
      localStateFiles: ['terraform.tfstate']
    });
    expect(JSON.stringify(iacStateFixture)).not.toMatch(/access_key|secret_key|sas_token/);
    const read = iacStateReadSchema.parse(iacStateResourcesFixture).state;
    expect(read.addresses).toContain('terraform_data.fila');
    const plan = iacBootstrapPlanSchema.parse(iacBootstrapFixture).plan;
    expect(plan.changes.map((change) => change.path)).toContain('infra/bootstrap/resource.tf');
    expect(plan.backendBlock).toMatch(/use_lockfile\s+= true/);
  });

  it('aceita o desenho proposto e o plano de geração do Terraform no modelo', () => {
    const draft = iacArchitectDraftSchema.parse(iacArchitectDraftFixture).draft;
    expect(draft.valid).toBe(true);
    expect(draft.blueprint?.service?.cpu).toBe(512);
    expect(draft.notes?.services[0]?.name).toBe('ECS Fargate');
    const generated = iacGeneratePlanSchema.parse(iacGeneratePlanFixture).plan;
    expect(generated.root).toBe('infra');
    expect(generated.changes.map((change) => change.path)).toContain('infra/modules/sqs/resource.tf');
    expect(generated.checks.every((check) => check.passed)).toBe(true);
    expect(generated.costs.length).toBeGreaterThan(0);
  });

  it('aceita as opções de geração por nuvem que o motor anuncia', () => {
    const { providers } = iacGenerateOptionsSchema.parse(iacGenerateOptionsFixture).options;
    expect(providers.map((provider) => provider.id)).toEqual(['aws', 'azure', 'gcp']);
    expect(providers.filter((provider) => provider.architectDraft).map((provider) => provider.id)).toEqual(['aws']);
    expect(providers.find((provider) => provider.id === 'azure')?.database.engines).toEqual(['postgres']);
  });

  it('aceita a proposta do agente da sessão conferida pelo motor, e a ausência dela', () => {
    const proposal = iacArchitectProposalSchema.parse(iacArchitectProposalFixture).proposal!;
    expect(proposal.path).toBe('.spock/iac-proposal.json');
    expect(proposal.blueprint?.provider).toBe('azure');
    expect(proposal.valid).toBe(false);
    expect(proposal.checks.filter((check) => !check.passed).map((check) => check.id)).toEqual(['account']);
    expect(iacArchitectProposalSchema.parse({ proposal: null }).proposal).toBeNull();
  });

  it('aceita a verificação de drift só com nomes de atributo e a estimativa marcada como tal', () => {
    const drift = iacOperationResultSchema.parse(iacDriftFixture).operation;
    expect(drift.kind).toBe('drift');
    expect(drift.drift?.map((item) => item.change)).toEqual(['changed', 'deleted']);
    const estimate = iacCostEstimateSchema.parse(iacCostEstimateFixture).estimate;
    expect(estimate.currency).toBe('USD');
    expect(estimate.monthlyFixed).toBe(117.27);
    expect(estimate.usageBased.every((line) => line.monthly === null)).toBe(true);
    expect(estimate.assumptions.join(' ')).toMatch(/free tier/);
  });

  it('aceita o custo de um plano com antes, depois e o que ficou de fora', () => {
    const plan = iacOperationListSchema.parse(iacOperationsFixture).operations[0]!;
    expect(plan.billables?.map((b) => b.type)).toContain('aws_ecs_service');
    expect(JSON.stringify(plan.billables)).not.toMatch(/senha/);
    const cost = iacPlanCostSchema.parse(iacPlanCostFixture).estimate;
    expect(cost.monthlyDelta).toBe(48.03);
    expect(cost.lines.find((line) => line.address === 'aws_db_instance.novo')?.after).toBeNull();
    expect(cost.uncovered).toEqual(['aws_ecs_task_definition', 'aws_sqs_queue']);
  });

  it('aceita o agendamento de drift e o que está na conta fora do state', () => {
    const view = iacDriftScheduleSchema.parse(iacDriftScheduleFixture).schedule;
    expect(view.intervals).toEqual([6, 12, 24, 168]);
    expect(view.schedule?.enabled).toBe(true);
    const drift = iacOperationResultSchema.parse(iacDriftFixture).operation;
    expect(drift.unmanaged?.map((item) => item.type)).toEqual(['aws_subnet', 'aws_s3_bucket']);
    expect(drift.unmanagedNotes?.[0]).toMatch(/não está liberada/);
  });
});

describe('contrato do Boot (fixtures do motor)', () => {
  it('o Project Boot, a consulta, o encaminhamento e a pergunta passam pelo schema', () => {
    const project = bootResponseSchema.parse(bootProjectFixture).boot;
    const answered = bootResponseSchema.parse(bootAnsweredFixture).boot;
    const handoff = bootResponseSchema.parse(bootHandoffFixture).boot;
    const clarify = bootResponseSchema.parse(bootClarifyFixture).boot;

    expect(project.mode).toBe('project');
    expect(project.result?.outcome).toBe('prepared');
    expect(answered.result?.outcome).toBe('answered');
    expect(answered.result?.changes).toEqual([]);
    expect(handoff.result?.outcome).toBe('handoff');
    expect(handoff.plan?.approvals.length).toBeGreaterThan(0);
    expect(clarify.state).toBe('awaitingClarification');
    expect(clarify.result?.alternatives.length).toBeGreaterThanOrEqual(2);
  });

  it('a intenção diz se o modelo ajudou: estágio e gasto, e só o léxico quando não há modelo', () => {
    const clarify = bootResponseSchema.parse(bootClarifyFixture).boot;
    const withModel = bootResponseSchema.parse({
      boot: {
        ...bootClarifyFixture.boot,
        intent: { ...bootClarifyFixture.boot.intent, source: 'model', modelStage: 'used' },
        modelUsage: { calls: 1, inputTokens: 1287, outputTokens: 30, model: 'gpt-4o-mini' }
      }
    }).boot;

    expect(clarify.intent?.source).toBe('text');
    expect(clarify.intent?.modelStage).toBe('unavailable');
    expect(clarify.modelUsage).toBeNull();
    expect(withModel.intent).toMatchObject({ source: 'model', modelStage: 'used' });
    expect(withModel.modelUsage).toEqual({ calls: 1, inputTokens: 1287, outputTokens: 30, model: 'gpt-4o-mini' });
    expect(() =>
      bootResponseSchema.parse({
        boot: { ...bootClarifyFixture.boot, intent: { ...bootClarifyFixture.boot.intent, modelStage: 'talvez' } }
      })
    ).toThrow();
  });

  it('a lista e o catálogo de capacidades passam pelo schema e dizem por que algo não está disponível', () => {
    const list = bootListSchema.parse(bootListFixture);
    const catalog = bootCapabilitiesSchema.parse(bootCapabilitiesFixture);

    expect(list.boots.length).toBeGreaterThan(0);
    expect(catalog.autonomy).toBe(1);
    const unavailable = catalog.capabilities.filter((capability) => capability.availability !== 'available');
    expect(unavailable.length).toBeGreaterThan(0);
    expect(unavailable.every((capability) => capability.reason !== null)).toBe(true);
    expect(catalog.capabilities.find((capability) => capability.id === 'infrastructure.apply')?.verdict).not.toBe(
      'allowed'
    );
    expect(catalog.capabilities.find((capability) => capability.id === 'management.tracking')?.parameters).toEqual([
      { name: 'weeks', label: 'Período em semanas', min: 2, max: 26 }
    ]);
    // O drift só abre a tela: nunca é execução direta, esteja disponível ou não nesta sessão do motor.
    expect(catalog.capabilities.find((capability) => capability.id === 'infrastructure.drift')?.mode).toBe('handoff');
  });

  it('nenhum registro guarda o texto do pedido além do campo request, e nenhum caminho do computador vaza', () => {
    const text = JSON.stringify([
      bootProjectFixture,
      bootAnsweredFixture,
      bootHandoffFixture,
      bootClarifyFixture,
      bootListFixture
    ]);

    expect(text).not.toMatch(/AppData|Users\\|mariliz-proj/);
  });
});

describe('contrato das rotinas (fixture do motor)', () => {
  it('lista as rotinas salvas com passos e gatilho manual', () => {
    const parsed = routineListSchema.parse(routineListFixture);

    expect(parsed.routines).toHaveLength(1);
    expect(parsed.routines[0]).toMatchObject({
      name: 'Linha do tempo',
      trigger: 'manual',
      enabled: true,
      steps: [{ capabilityId: 'platform.timeline' }]
    });
  });
});

describe('contrato das regras "sempre permitir" (fixtures do motor)', () => {
  const ruleWithoutUses = () => {
    const { id, kind, scope, createdAt } = permissionRuleList.rules[0]!;
    return { id, kind, scope, createdAt };
  };

  it('lista só as regras ativas, sem o projeto nem a versão da política, com o uso contado na auditoria', () => {
    const parsed = permissionRuleListSchema.parse(permissionRuleList);

    expect(parsed.rules).toHaveLength(1);
    expect(parsed.rules[0]).toMatchObject({ kind: 'file.write', scope: 'decision-record' });
    expect(Object.keys(permissionRuleList.rules[0] ?? {}).sort()).toEqual(['createdAt', 'id', 'kind', 'scope', 'uses']);
    expect(parsed.rules[0]?.uses).toEqual({
      approvals: 1,
      actions: 1,
      lastUsedAt: '2026-12-01T09:30:00.0000000+00:00',
      skipped: 1
    });
    expect(parsed.usesSince).toBe('2026-12-01T09:00:00.0000000+00:00');
    expect(parsed.usesComplete).toBe(true);
  });

  it('motor anterior à contagem, sem uses nem cobertura, ainda lê: uso sem dado e cobertura desconhecida', () => {
    const rule = ruleWithoutUses();
    const parsed = permissionRuleListSchema.parse({ rules: [rule] });

    expect(parsed.rules[0]?.uses).toBeNull();
    expect(parsed.usesSince).toBeNull();
    expect(parsed.usesComplete).toBe(true);
    expect(
      permissionRuleListSchema.parse({ rules: [{ ...rule, uses: null }], usesSince: null }).rules[0]?.uses
    ).toBeNull();
  });

  it('criar devolve a regra no formato da lista, sem uso (a regra pode já existir), e revogar confirma', () => {
    const listed = ruleWithoutUses();

    expect(Object.keys(permissionRuleAdd.rule)).toEqual(Object.keys(listed));
    expect(permissionRuleAddResultSchema.parse(permissionRuleAdd).rule).toEqual({ ...listed, uses: null });
    expect(permissionRuleRevokeResultSchema.parse(permissionRuleRevoke)).toEqual({ revoked: true });
  });

  it('o evento approval.auto_granted traz a regra e as ações que ela aprovou', () => {
    const parsed = approvalAutoGrantedDataSchema.parse(autoGrantedFixture);

    expect(parsed.ruleIds).toEqual(['rul-0123456789ab']);
    expect(parsed.actionIds).toEqual(['act-decisao-impacto']);
    expect(approvalAutoGrantedDataSchema.safeParse({ ...autoGrantedFixture, ruleIds: [] }).success).toBe(false);
  });
});

describe('registro de entregas de contexto', () => {
  it('o efeito no resultado traz as contagens de cada grupo e o estado da execução de cada entrega', () => {
    const effect = contextDeliveryEffectSchema.parse(contextDeliveriesEffect);
    expect(effect.kinds).toEqual(['workflow']);
    expect(effect.withContext).toEqual({ runs: 2, completed: 1, completedWithLimitations: 0, failed: 1, open: 0 });
    expect(effect.withoutContext.runs).toBe(1);
    expect(effect.runs.map((run) => run.state)).toEqual(['failed', 'completed']);
    expect(effect.minimumClosedRuns).toBeGreaterThan(0);
  });

  it('o efeito aberto por qualidade e tamanho traz uma fonte de veredito por tipo e células com contagens', () => {
    const { breakdown } = contextDeliveryEffectSchema.parse(contextDeliveriesEffectBreakdown);
    expect(breakdown?.retentionLimit).toBe(300);
    expect(breakdown?.impactManyFilesFrom).toBe(4);
    expect(breakdown?.kinds.map((kind) => [kind.kind, kind.verdictSource])).toEqual([
      ['apply', 'code_review'],
      ['workflow', 'judge']
    ]);
    const workflow = breakdown!.kinds.find((kind) => kind.kind === 'workflow')!;
    expect(workflow.byQuality.map((row) => [row.quality, row.cell.runs])).toEqual([
      ['complete', 2],
      ['degraded', 3],
      ['unknown', 1]
    ]);
    expect(workflow.byQuality[1]!.cell.verdicts).toEqual([
      { status: 'passed', count: 1 },
      { status: 'below_minimum', count: 1 },
      { status: 'none', count: 1 }
    ]);
    expect(workflow.bySize.map((row) => row.size)).toEqual(['few', 'many', 'unknown']);
    expect(workflow.byQualityAndSize).toHaveLength(4);
  });

  it('motor anterior ao detalhamento não o traz, e a leitura simples segue valendo', () => {
    const effect = contextDeliveryEffectSchema.parse({ ...contextDeliveriesEffect, breakdown: undefined });
    expect(effect.breakdown).toBeUndefined();
    expect(effect.withContext.runs).toBe(2);
  });

  it('qualidade, faixa e status que a tela ainda não conhece passam como vieram', () => {
    const parsed = contextDeliveryEffectSchema.parse({
      ...contextDeliveriesEffectBreakdown,
      breakdown: {
        deliveriesRead: 0,
        retentionLimit: 300,
        impactManyFilesFrom: 4,
        kinds: [
          {
            kind: 'novo',
            verdictSource: 'outra_fonte',
            byQuality: [
              {
                quality: 'parcial',
                cell: {
                  runs: 1,
                  completed: 1,
                  completedWithLimitations: 0,
                  failed: 0,
                  open: 0,
                  verdicts: [{ status: 'x', count: 1 }]
                }
              }
            ],
            bySize: [],
            byQualityAndSize: []
          }
        ]
      }
    });
    expect(parsed.breakdown?.kinds[0]?.byQuality[0]?.quality).toBe('parcial');
  });

  it('a lista traz canal, foco, classificação e atualidade de cada item, da entrega mais nova para a mais antiga', () => {
    const { deliveries } = contextDeliveryListSchema.parse(contextDeliveriesList);
    expect(deliveries.map((delivery) => delivery.channel)).toEqual(['internal', 'ide.mcp', 'ide.hook']);
    expect(deliveries[1]!.focus).toEqual({ kind: 'folder', value: 'src/Pedidos' });
    const sources = deliveries.flatMap((delivery) => delivery.sources);
    expect(new Set(sources.map((source) => source.classification))).toEqual(
      new Set(['declared', 'discovered', 'approved', 'reference'])
    );
    expect(sources.find((source) => source.classification === 'approved')?.freshness).toBe('stale');
  });

  it('o registro não carrega texto de contexto, só origem e hash', () => {
    const { delivery } = contextDeliveryResultSchema.parse(contextDelivery);
    expect(delivery.reused).toBe(true);
    expect(delivery.sources[0]).not.toHaveProperty('text');
    expect(
      contextDeliveryResultSchema.safeParse({ delivery: { ...delivery, sources: [{ section: 'x' }] } }).success
    ).toBe(false);
  });
});

describe('registro das buscas por texto', () => {
  it('a lista traz os desfechos que a tela distingue, da busca mais nova para a mais antiga', () => {
    const { executions } = searchExecutionListSchema.parse(searchExecutionsList);
    expect(executions.map((execution) => execution.outcome)).toEqual(['withheld', 'empty', 'delivered', 'notIndexed']);
    expect(executions.every((execution) => execution.origin === 'app.search')).toBe(true);
    // Sem índice não há geração nem termos: os dois vêm nulos, não zerados.
    expect(executions[3]).toMatchObject({ indexGeneration: null, termCount: null, retrieved: 0 });
    expect(executions[0]).not.toHaveProperty('trace');
  });

  it('a busca entregue traz o rastro inteiro, com o BM25 bruto e as parcelas do RRF', () => {
    const { execution } = searchExecutionResultEnvelopeSchema.parse(searchExecutionFixture);
    expect(execution.results[0]).toMatchObject({ delivered: true, path: 'src/Loja/Pedidos/Fechamento.cs' });
    expect(execution.results[0]).not.toHaveProperty('text');
    const traced = execution.trace!.results[0]!;
    expect(traced.fusion).toBe('channels');
    expect(traced.passes[0]!.lexical!.bm25).toBeLessThan(0);
    expect(traced.passes[0]!.lexical!.rrf).toBeCloseTo(1 / 61, 10);
    expect(traced.passes[0]!.symbol).toBeNull();
    expect(execution.trace!.parameters).toMatchObject({ rrfK: 60, candidatesPerChannel: 50, perFile: 2 });
  });

  it('trecho retido chega sem caminho, título e linha, no resultado e no rastro', () => {
    const { execution } = searchExecutionResultEnvelopeSchema.parse(searchExecutionWithheld);
    expect(execution.outcome).toBe('withheld');
    expect(execution.results[0]).toMatchObject({ delivered: false, path: null, heading: null, startLine: null });
    const traced = execution.trace!.results[0]!;
    expect(traced.withheld).toBe(true);
    expect(traced).not.toHaveProperty('filePath');
    expect(traced).not.toHaveProperty('chunkId');
  });

  it('um rastro de formato que a tela não lê vira "sem rastro", e o resto da busca continua legível', () => {
    const raw = { execution: { ...searchExecutionFixture.execution, trace: { strategy: 'antigo' } } };
    const { execution } = searchExecutionResultEnvelopeSchema.parse(raw);
    expect(execution.trace).toBeNull();
    expect(execution.results).toHaveLength(1);
    expect(
      searchExecutionResultEnvelopeSchema.safeParse({
        execution: { ...searchExecutionFixture.execution, results: 'x' }
      }).success
    ).toBe(false);
  });

  it('o resumo traz numerador e denominador de cada número, e a preferência do projeto', () => {
    const { summary } = searchSummaryResultSchema.parse(searchExecutionsSummary);
    expect(summary.noResult).toEqual({ executions: 2, searched: 3 });
    expect(summary.durationMs).toEqual({ median: 3, p95: 3, samples: 3 });
    expect(summary.chunks).toEqual({ retrieved: 2, delivered: 1, withheld: 1 });
    expect(summary.days[0]).toMatchObject({ day: '2026-12-07', executions: 4, noResult: 2, failed: 0 });
    expect(searchPreferencesSchema.parse(searchPreferencesFixture)).toEqual({ keepQueryText: true });
    expect(
      searchSummaryResultSchema.safeParse({ summary: { ...searchExecutionsSummary.summary, executions: -1 } }).success
    ).toBe(false);
  });
});

describe('medição da busca contra o gabarito do projeto', () => {
  it('sem arquivo não há gabarito, e o motor diz onde ele deveria estar e o que aceita', () => {
    const { dataset } = searchEvalDatasetResultSchema.parse(searchEvalsDatasetMissing);
    expect(dataset).toMatchObject({ path: '.spock/search-evals.json', state: 'missing', hash: null, questions: 0 });
    expect(dataset.limits).toEqual({ questions: 200, questionLength: 300, bytes: 1048576 });
    expect(dataset.types).toEqual(['structure', 'impact', 'history', 'decision', 'convention']);
  });

  it('o gabarito com problema vem sem perguntas e com cada problema em texto', () => {
    const { dataset } = searchEvalDatasetResultSchema.parse(searchEvalsDatasetInvalid);
    expect(dataset).toMatchObject({ state: 'invalid', questions: 0, cases: [], problemsTotal: 1 });
    expect(dataset.problems[0]).toContain("o tipo 'library' depende de documentos que o motor monta");
  });

  it('o gabarito válido traz as perguntas e o hash do arquivo', () => {
    const { dataset } = searchEvalDatasetResultSchema.parse(searchEvalsDataset);
    expect(dataset).toMatchObject({ state: 'valid', projectName: 'loja', questions: 3, problemsTotal: 0 });
    expect(dataset.hash).toMatch(/^[0-9a-f]{64}$/);
    expect(dataset.cases.map((item) => item.id)).toEqual(['romaneio', 'frete-padrao', 'sem-resposta']);
    expect(dataset.cases[1]).toMatchObject({ reject: ['src/Loja/Pedidos/Fechamento.cs'] });
  });

  it('a medição traz cada média com o que entrou na conta e não carrega o texto das perguntas', () => {
    const { run } = searchEvalRunResultSchema.parse(searchEvalsRun);
    expect(run.ks).toEqual([1, 3, 5]);
    expect(run.summary).toMatchObject({
      questions: 3,
      expected: 4,
      mrr: 0.6667,
      reciprocalSum: 2,
      answered: 2,
      empty: 1
    });
    expect(run.summary.at[2]).toMatchObject({ k: 5, recall: 0.6667, recallSum: 2, expectedFound: 3, hits: 2 });
    // A média das perguntas (2 ÷ 3) e a soma dos arquivos (3 de 4) são contas diferentes, e as duas vêm.
    expect(run.summary.at[2]!.recallSum / run.summary.questions).toBeCloseTo(run.summary.at[2]!.recall, 4);
    expect(run.questions[0]).not.toHaveProperty('question');
    expect(run.questions[2]).toMatchObject({ documents: [], firstPosition: 0, reciprocalRank: 0 });
    // Um documento do motor ocupa posição na lista, como ocupa para quem busca.
    expect(run.questions[1]!.documents.some((path) => path.startsWith('@reference/'))).toBe(true);
    expect(run.datasetHash).toBe(searchEvalsDataset.dataset.hash);
    expect(
      searchEvalRunResultSchema.safeParse({
        run: { ...searchEvalsRun.run, summary: { ...searchEvalsRun.run.summary, mrr: 1.2 } }
      }).success
    ).toBe(false);
  });

  it('a lista de medições vem sem as perguntas e diz quantas ficam guardadas', () => {
    const { runs, retention } = searchEvalRunListSchema.parse(searchEvalsRunsList);
    expect(retention).toBe(20);
    expect(runs).toHaveLength(1);
    expect(runs[0]).not.toHaveProperty('questions');
    expect(runs[0]!.id).toBe(searchEvalsRun.run.id);
  });
});

describe('registro de conhecimento e biblioteca compartilhada', () => {
  it('a lista do registro traz os quatro estados que a tela revisa e a atualidade de cada um', () => {
    const { entries } = knowledgeRegistryListSchema.parse(knowledgeRegistryList);
    expect(new Set(entries.map((entry) => entry.state))).toEqual(
      new Set(['candidate', 'valid', 'superseded', 'invalidated'])
    );
    expect(entries.find((entry) => entry.state === 'superseded')?.supersededBy).not.toBeNull();
    expect(entries.find((entry) => entry.supersedes)?.state).toBe('valid');
    expect(new Set(entries.map((entry) => entry.freshness))).toEqual(new Set(['fresh', 'stale', 'anchor_missing']));
    expect(entries.find((entry) => entry.state === 'candidate')?.conflictsWith).toHaveLength(1);
    expect(entries.find((entry) => entry.state === 'invalidated')?.decisionNote).toBe('O módulo foi reescrito.');
  });

  it('a resposta de uma decisão traz o registro sem a atualidade', () => {
    const { entry } = knowledgeRegistryEntrySchema.parse(knowledgeRegistryEntry);
    expect(entry.state).toBe('candidate');
    expect('freshness' in entry).toBe(false);
    expect(
      knowledgeRegistryEntrySchema.safeParse({ entry: { ...entry, anchors: [{ path: 'src/a.cs' }] } }).success
    ).toBe(false);
  });

  it('o plano de gravação no repositório traz o arquivo exato e o hash a que a gravação fica ligada', () => {
    const { plan } = repositoryPlanSchema.parse(knowledgeRegistryPublishPlan);
    expect(plan.path).toMatch(/^\.spock\/knowledge\/kn-[0-9a-f]{12}\.md$/);
    expect(plan.placement).toBe('absent');
    expect(plan.findings).toEqual([]);
    expect(plan.content).toContain('spock-knowledge: 1');
    expect(plan.sha256).toHaveLength(64);
  });

  it('a pasta do repositório distingue o que o Spock gravou, o que veio de um clone e o que não tem o formato', () => {
    const { repository } = repositoryStatusSchema.parse(knowledgeRegistryRepository);
    expect(repository.folder).toBe('.spock/knowledge');
    expect(repository.files.map((file) => file.state)).toEqual(['published', 'new', 'invalid']);
    expect(repository.files[0]?.entryId).not.toBeNull();
    expect(repository.files[2]?.reason).not.toBeNull();
  });

  it('trazer do repositório devolve candidatos, nunca conhecimento válido, e o motivo do que ficou de fora', () => {
    const result = repositoryImportSchema.parse(knowledgeRegistryImport);
    expect(result.found).toBe(1);
    expect(result.proposed.map((entry) => entry.state)).toEqual(['candidate']);
    expect(result.proposed[0]?.origin.source).toBe('repository');
    expect(result.skipped).toEqual([]);
  });

  it('a conferência da promoção devolve todos os achados de uma vez, com o trecho para destacar', () => {
    const { findings } = sharedCheckSchema.parse(knowledgeSharedCheck);
    expect(findings.map((finding) => finding.code)).toEqual(['project-name', 'anchor', 'stack']);
    expect(findings[0]).toMatchObject({ field: 'whatIs', match: 'acme-orders' });
    expect(
      sharedCheckSchema.parse({ findings: [{ code: 'secret', field: 'problem', message: 'x', match: null }] })
        .findings[0]!.match
    ).toBeNull();
  });

  it('a biblioteca lista o nome do projeto de origem e o estado do registro dele ao lado do conhecimento', () => {
    const { entries } = sharedListSchema.parse(knowledgeSharedList);
    expect(entries).toHaveLength(1);
    expect(entries[0]).toMatchObject({
      state: 'active',
      sourceProject: 'Projeto de exemplo',
      sourceState: 'valid',
      technologies: ['dotnet']
    });
    expect(sharedListSchema.safeParse({ entries: [{ ...entries[0], sourceProject: undefined }] }).success).toBe(false);
  });

  it('a promoção devolve o conhecimento sem o nome do projeto de origem', () => {
    const { entry } = sharedEntryResultSchema.parse(knowledgeSharedEntry);
    expect(entry.demotedAt).toBeNull();
    expect('sourceProject' in entry).toBe(false);
  });

  it('o consumo nasce fechado, e ligado conta quantos conhecimentos valem para as stacks do projeto', () => {
    expect(sharedConsumptionSchema.parse(knowledgeSharedConsumptionClosed).consumption.enabled).toBe(false);
    expect(sharedConsumptionSchema.parse(knowledgeSharedConsumption).consumption).toEqual({
      enabled: true,
      stacks: ['dotnet'],
      available: 1
    });
  });
});

describe('contrato da inteligência criada na tarefa (fixture do motor)', () => {
  it('traz cada arquivo com tipo, mudança, origem e se já foi commitado, e as contagens', () => {
    const { intelligence } = executionIntelligenceResultSchema.parse(executionIntelligenceFixture);

    expect(intelligence.items.map((item) => [item.kind, item.change, item.origin, item.committed])).toEqual([
      ['agent', 'created', 'agent', true],
      ['decision', 'created', 'agent', false],
      ['knowledge', 'created', 'agent', false]
    ]);
    expect(intelligence.counts).toEqual({
      created: 3,
      modified: 0,
      removed: 0,
      attention: 1,
      inPullRequest: 1,
      uncommitted: 2
    });
  });

  it('um arquivo com segredo vem com o motivo, e o conteúdo nunca vem', () => {
    const { intelligence } = executionIntelligenceResultSchema.parse(executionIntelligenceFixture);
    const blocked = intelligence.items.find((item) => item.reason !== null);

    expect(blocked?.path).toBe('.spock/decisions/acesso.md');
    expect(JSON.stringify(intelligence)).not.toContain('AKIA');
  });

  it('recusa uma origem ou uma mudança que o motor não conhece', () => {
    const [first] = executionIntelligenceFixture.intelligence.items;
    const withValue = (patch: Record<string, unknown>) => ({
      intelligence: { ...executionIntelligenceFixture.intelligence, items: [{ ...first, ...patch }] }
    });

    expect(() => executionIntelligenceResultSchema.parse(withValue({ origin: 'robo' }))).toThrow();
    expect(() => executionIntelligenceResultSchema.parse(withValue({ change: 'moved' }))).toThrow();
  });

  it('a inspeção de um motor anterior (sem validações) continua valendo, com valores neutros', () => {
    const older: Record<string, unknown> = { ...projectHarnessFixture.harness.intelligence };
    delete older.recovered;
    delete older.checks;
    delete older.nextStep;

    const { harness } = projectHarnessResultSchema.parse({
      harness: { ...projectHarnessFixture.harness, intelligence: older }
    });

    expect(harness.intelligence).toMatchObject({ recovered: 0, checks: [], nextStep: null });
  });
});

describe('contrato do harness do projeto (fixture do motor)', () => {
  it('traz o estado, as peças achadas e o que o Spock gravou', () => {
    const { harness } = projectHarnessResultSchema.parse(projectHarnessFixture);

    expect(harness).toMatchObject({
      state: 'configured',
      instructions: ['.claude/CLAUDE.md'],
      skills: ['tlc-spec-driven'],
      specCycle: true,
      managedBySpock: false
    });
    expect(harness.gates).toEqual(['.claude/skills/tlc-spec-driven/scripts/check_commit.py']);
  });

  it('diz se o Harness aplicado está na base da tarefa, e um motor sem essa conferência continua valendo', () => {
    const { harness } = projectHarnessResultSchema.parse(projectHarnessFixture);
    expect(harness.versioning).toMatchObject({ state: 'not_applied', missingFiles: [] });

    const missing = projectHarnessResultSchema.parse({
      harness: {
        ...projectHarnessFixture.harness,
        versioning: { state: 'missing', missingFiles: ['spock.yaml'], message: 'Commite o Harness.' }
      }
    });
    expect(missing.harness.versioning?.missingFiles).toEqual(['spock.yaml']);

    const older: Record<string, unknown> = { ...projectHarnessFixture.harness };
    delete older.versioning;
    expect(projectHarnessResultSchema.parse({ harness: older }).harness.versioning).toBeUndefined();
    expect(() =>
      projectHarnessResultSchema.parse({
        harness: { ...projectHarnessFixture.harness, versioning: { state: 'talvez', missingFiles: [], message: '' } }
      })
    ).toThrow();
  });

  it('recusa um estado que o motor não diz', () => {
    expect(() =>
      projectHarnessResultSchema.parse({ harness: { ...projectHarnessFixture.harness, state: 'ok' } })
    ).toThrow();
  });
});

describe('contrato do turno de conversa (fixture do motor)', () => {
  it('a resposta respondida, com a leitura que o modelo pediu, passa pelo Zod da interface', () => {
    const { turn } = conversationTurnResponseSchema.parse(conversationTurnAnswered);
    expect(turn.state).toBe('answered');
    expect(turn.tools.map((tool) => [tool.capabilityId, tool.status])).toEqual([
      ['engineering.project_overview', 'completed']
    ]);
    expect(turn.limited).toBe(false);
  });

  it('a busca no projeto chega com o texto procurado e a manchete que o motor escreveu', () => {
    const { turn } = conversationTurnResponseSchema.parse(conversationTurnSearched);
    expect(turn.tools).toHaveLength(1);
    expect(turn.tools[0]).toMatchObject({
      capabilityId: 'engineering.knowledge_search',
      status: 'completed',
      query: 'romaneio de despacho'
    });
  });
});

describe('contrato do andamento do agente na tarefa (fixture do motor)', () => {
  it('traz o estado, o trabalho que o git mostra, o PR da branch e o que o Spock não vê', () => {
    const { agent } = agentActivityResultSchema.parse(agentActivityFixture);

    expect(agent.status).toBe('completed');
    expect(agent.work).toMatchObject({ branchExists: true, commitsAhead: 3, uncommittedFiles: 0 });
    expect(agent.pullRequest).toMatchObject({ number: 31, state: 'open', source: 'provider' });
    expect(agent.stacked).toBe(true);
    expect(agent.baseBranch).toBe('spock/feat/APP-0-anterior');
    expect(agent.pullRequest?.base).toBe(agent.baseBranch);
    expect(agent.milestones.map((milestone) => milestone.phase)).toEqual(['started', 'done']);
    expect(agent.limitations.length).toBeGreaterThan(0);
  });

  it('recusa um estado, uma fase ou um estado de PR que o motor não conhece', () => {
    const withAgent = (patch: Record<string, unknown>) => ({ agent: { ...agentActivityFixture.agent, ...patch } });

    expect(() => agentActivityResultSchema.parse(withAgent({ status: 'sleeping' }))).toThrow();
    expect(() =>
      agentActivityResultSchema.parse(
        withAgent({ milestones: [{ at: 'x', phase: 'paused', source: 'agent', note: null }] })
      )
    ).toThrow();
    expect(() =>
      agentActivityResultSchema.parse(
        withAgent({ pullRequest: { ...agentActivityFixture.agent.pullRequest, state: 'pending' } })
      )
    ).toThrow();
  });

  it('sem trabalho, sem PR e sem avisos é um estado válido ("nenhum agente")', () => {
    const { agent } = agentActivityResultSchema.parse({
      agent: {
        ...agentActivityFixture.agent,
        status: 'none',
        agent: null,
        summary: null,
        startedAt: null,
        lastSignalAt: null,
        finishedAt: null,
        pullRequest: null,
        milestones: []
      }
    });

    expect(agent.status).toBe('none');
  });
});

describe('contrato do texto do foco (golden do motor)', () => {
  it('a resposta que o motor gera passa pelo schema, com o tamanho dentro do teto e os pontos cegos', () => {
    const parsed = contextFocusSchema.parse(contextFocusGolden);

    expect(parsed.state).toBe('read');
    expect(parsed.text).toHaveLength(parsed.characters);
    expect(parsed.characters).toBeLessThanOrEqual(parsed.maxCharacters);
    expect(parsed.blindSpots.length).toBeGreaterThan(0);
  });

  it('um texto lido ausente ou acima do teto que o motor declarou não passa', () => {
    expect(contextFocusSchema.safeParse({ ...contextFocusGolden, text: null }).success).toBe(false);
    expect(contextFocusSchema.safeParse({ ...contextFocusGolden, maxCharacters: 10 }).success).toBe(false);
  });
});
