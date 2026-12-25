using Mariliz.Application.Databases;
using Mariliz.Application;
using Mariliz.Application.AiTools;
using Mariliz.Application.Analysis;
using Mariliz.Application.Models;
using Mariliz.Application.Models.Local;
using Mariliz.Application.Protocol;
using Mariliz.Application.Scaffold;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Management.Assistant;
using Mariliz.Application.Management.Investigation;
using Mariliz.Application.Mcp;
using Mariliz.Application.Permissions;
using Mariliz.Application.Audit;
using Mariliz.Application.Boot;
using Mariliz.Application.Context;
using Mariliz.Application.Iac;
using Mariliz.Application.Ideas;
using Mariliz.Application.GitIgnore;
using Mariliz.Application.Security;
using Mariliz.Application.Quality;
using Mariliz.Application.Registry;
using Mariliz.Application.Quality.Git;
using Mariliz.Runtime;
using Mariliz.Application.Timeline;
using Mariliz.Application.Trace;
using Mariliz.Application.Workflows;
using Mariliz.Application.Routines;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Cloud;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Infrastructure.Iac;
using Mariliz.Infrastructure.Local;
using Mariliz.Infrastructure.Permissions;
using Mariliz.Infrastructure.Reporting;
using Mariliz.Infrastructure.Routines;
using Mariliz.Infrastructure.Settings;

// stdout é exclusivo do protocolo; qualquer diagnóstico vai para stderr.
using var cts = LocalEngine.ConfigureConsole();

if (args is [IdeConnection.ServerArgument, ..]) return await McpEntry.RunAsync(args[1..], cts.Token);
if (args is ["version"])
{
    Console.WriteLine(BuildInfo.Version);
    return 0;
}
if (args is [ContextHookEntry.Command, ..]) return ContextHookEntry.Run(args[1..]);
if (args is [DatabaseEntry.Command, ..]) return await DatabaseEntry.RunAsync(args[1..], cts.Token);
// O host inicia o motor sem argumentos. Um argumento que não se entende (do lançador spock, por exemplo) não pode virar um
// sidecar parado esperando o protocolo na entrada.
if (args.Length > 0)
{
    Console.Error.WriteLine($"Argumento desconhecido: {args[0]}. Use: spock mcp --project-dir <pasta> | spock db --project-dir <pasta> | spock context session | spock context prompt | spock context stop | spock version");
    return 2;
}

// Só o motor que o host mantém vivo envia relatórios de erro (ADR-0012); sem as variáveis do host, isto é um objeto que não faz nada.
var errorReporter = ErrorReportingEntry.Start(Environment.GetEnvironmentVariable);
var relay = new EventRelay();
var engine = LocalEngine.Create(FileRunStore.DefaultDataRoot(), relay.Emit, rememberWorkspaces: true);
using var transport = new HttpsModelTransport();
// Um só tokenizador no motor: cada instância carrega o vocabulário por conta própria.
var tokenizers = new TiktokenTokenizers();
// A mesma escolha alimenta a tela de modelos locais e o gateway: o que a pessoa põe em uso é o que responde.
var localSelection = new FileLocalModelSelection(engine.DataRoot);
using var openRouterCatalog = new OpenRouterCatalogClient();
var openRouterCache = new FileOpenRouterCatalogCache(engine.DataRoot);
var aiTuning = new FileLocalAiTuningStore(engine.DataRoot);
var aiMetrics = new FileLocalAiMetricsStore(engine.DataRoot);
using var preferLocal = new PreferLocalEngine(new LlamaCppEngine(engine.DataRoot, tuning: aiTuning), new OllamaEngine());
var aiPolicy = new FileLocalAiPolicyStore(engine.DataRoot);
var localServer = new LocalAiGovernor(preferLocal, aiPolicy, aiMetrics);
var models = new ModelGateway(engine.Settings, transport, chat: transport, checks: new FileModelCheckStore(engine.DataRoot), clock: engine.Clock,
    preferences: new FileModelPreferences(engine.DataRoot), budgets: new FileModelBudgets(engine.DataRoot),
    compatibleGateways: new FileCompatibleGatewayStore(engine.DataRoot), localModel: localSelection,
    openRouterCatalog: openRouterCatalog, openRouterCache: openRouterCache,
    localEngine: preferLocal, localServer: localServer);
var localModels = new LocalModelService(preferLocal, new SystemHardwareProbe(), localSelection, localServer, aiPolicy, aiMetrics);
using var modelAccess = new LocalModelAccess(new ModelBroker(models));
var aiRuntime = new LoopbackAiRuntime();
// Antes dos workflows: o que um projeto autorizou como contexto entra no índice do workflow.
using var connectorTransport = new HttpsConnectorTransport();
// Só o motor do aplicativo escreve no provedor (publicar o resultado de uma avaliação, depois da confirmação da pessoa): os MCPs das IDEs não recebem este transporte.
using var connectorWriteTransport = new HttpsConnectorWriteTransport();
// Só é usada quando a pessoa pede a consulta de vulnerabilidades numa revisão; nada vai à rede antes disso.
using var osv = new OsvVulnerabilitySource();
var integrations = LocalIntegrationHub.Create(engine.DataRoot, engine.Workspace, engine.Clock, connectorTransport, relay.Emit, connectorWriteTransport);
// Antes dos workflows, que montam o contexto com as decisões como memória do índice.
var decisionStore = new FileDecisionStore(engine.DataRoot);
var decisionMemory = new DecisionMemory(engine.Workspace, decisionStore);
// O conhecimento aprovado entra na mesma lista de fontes que as decisões: quem sincroniza apaga o que não veio.
var knowledgeStore = new FileKnowledgeStore(engine.DataRoot);
var approvedKnowledge = new ApprovedKnowledgeMemory(engine.Workspace, knowledgeStore, engine.Files);
// A biblioteca local entra na lista do projeto que ligou o consumo, filtrada pela stack do perfil dele.
var profileStore = new FileTechnologyProfileStore(engine.DataRoot);
var sharedStore = new FileSharedKnowledgeStore(engine.DataRoot);
var sharedAccess = new SharedKnowledgeAccess(sharedStore, profileStore, integrations.Audit);
var sharedKnowledgeMemory = new SharedKnowledgeMemory(engine.Workspace, sharedAccess);
var knowledgeRefreshStore = new FileKnowledgeRefreshStore(engine.DataRoot);
// A mesma lista de fontes do fluxo (WorkflowContextBuilder): quem sincroniza apaga do índice o que não veio na lista.
// As execuções e revisões do Spock entram como documentos ancorados nos arquivos do diff.
var reviewStore = new FileReviewStore(engine.DataRoot);
var hostResolver = new SystemHostResolver();
var workMemory = new SpockWorkMemory(engine.Workspace, engine.Store, reviewStore);
var releaseDocuments = new ReleaseDocuments(engine.Runner);
var knowledgeRefresh = new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(engine.Files, integrations.ExternalKnowledge, decisionMemory, approvedKnowledge, sharedKnowledgeMemory, workMemory, releaseDocuments),
    aiRuntime, aiRuntime, knowledgeRefreshStore, engine.DataRoot, engine.Clock, knowledgeRefreshStore, new GitTrackedReader(engine.Runner),
    new GitHistoryReader(engine.Runner));
// O ContextEngine antes dos workflows: o fluxo de engenharia leva o pacote dele ao modelo junto com os trechos que busca.
// Credenciais da cloud ficam onde o SDK de cada provedor as procura; a trilha é a mesma das integrações.
// Só aqui o hub recebe o executor de processos: o login do CLI da nuvem é uma ação da pessoa na interface, nunca do MCP.
var cloud = LocalCloudHub.Create(engine.DataRoot, engine.Workspace, engine.Clock, integrations.Audit, engine.Runner, relay.Emit);
var harnessStatus = new HarnessStatusService(engine.Workspace, engine.Files, engine.Clock);
var contextDeliveries = new FileContextDeliveryStore(engine.DataRoot);
ContextDeliveryRetention.Apply(contextDeliveries);
var searchExecutions = new FileSearchExecutionStore(engine.DataRoot);
SearchExecutionRetention.Apply(searchExecutions);
using var composition = new EngineComposition(engine.DataRoot, engine.Clock, integrations.Audit, engine.Runner, BuildEdition.IacPolicy());
var contextEngine = new ContextEngine(engine.Workspace, harnessStatus, profileStore, tokenizers, engine.Clock, integrations, cloud,
    sources: composition.ContextSources(engine.Workspace, integrations, aiRuntime, engine.Files), index: knowledgeRefreshStore,
    deliveries: contextDeliveries, cache: new ContextPackageCache());
var workflowContext = new WorkflowContextBuilder(engine.Workspace, aiRuntime, engine.Files, engine.Runner, engine.DataRoot, integrations.ExternalKnowledge,
    decisionMemory, knowledgeRefresh, approvedKnowledge, sharedKnowledgeMemory, workMemory, releaseDocuments,
    new ContextPackageFacts(contextEngine, models));
var permissionRules = new FilePermissionRuleStore(engine.DataRoot, integrations.Audit);
var localePrefs = new FileLocalePreferenceStore(engine.DataRoot);
var updatePrefs = new FileUpdatePreferenceStore(engine.DataRoot);
var workflows = new WorkflowService(engine.Workspace, aiRuntime, engine.Tracker, engine.Clock, engine.Store, workflowContext, modelAccess,
    new FileEvalRecords(engine.DataRoot), new ProjectActionExecutor(engine.Workspace, engine.Files), permissionRules, integrations.Audit, localePrefs, new FileBootStore(engine.DataRoot));
// Uma execução que a queda anterior deixou "em andamento" não vai terminar: vira falha antes de qualquer pedido.
if (WorkflowRecovery.MarkInterrupted(engine.Store, engine.Clock, Console.Error.WriteLine) is > 0 and var interrupted)
    await Console.Error.WriteLineAsync($"{interrupted} execução(ões) interrompida(s) pela queda anterior foram marcadas como falha.");
// A mesma queda também deixa a execução de testes no navegador pela metade: vira interrompida, com os cenários que faltam marcados.
var assessmentStore = new FileAssessmentStore(engine.DataRoot);
var assessmentDataStore = new FileAssessmentDataStore(engine.DataRoot);
if (Mariliz.Application.Quality.Assessment.AssessmentRecovery.MarkInterrupted(engine.Store, assessmentStore, assessmentStore, engine.Clock, Console.Error.WriteLine, assessmentDataStore) is > 0 and var assessmentsInterrupted)
    await Console.Error.WriteLineAsync($"{assessmentsInterrupted} execução(ões) de avaliação interrompida(s) pela queda anterior foram marcadas como falha.");
var management = composition.Management(engine.Workspace, integrations);
integrations.Sync.Finished += (integration, run) =>
{
    if (run.Status is SyncStatus.Succeeded) management.CaptureRisks(integration.ProjectId);
};
var runs = new RunQueries(engine.Tracker, engine.Store,
    new RunCatalog(engine.Store, engine.Workspace, engine.Tracker, new RunLinkService(engine.Store, engine.Store, integrations, engine.Workspace, engine.Clock)),
    engine.Files, engine.Workspace);
var assistant = new ManagementAssistant(management, integrations, engine.Workspace, models, engine.Clock, engine.Store, localePrefs);
var decisions = new DecisionService(engine.Workspace, decisionStore, engine.Store, assistant.Evidence, integrations.Audit, engine.Clock);
var knowledgeRegistry = new KnowledgeRegistryService(engine.Workspace, knowledgeStore, engine.Files, integrations.Audit, engine.Clock);
var identityReader = new ProjectIdentityReader(engine.Workspace, engine.Files, integrations.ExternalKnowledge);
var knowledgeRepository = new KnowledgeRepositoryService(engine.Workspace, knowledgeStore, engine.Files, identityReader.Read, knowledgeRegistry, integrations.Audit);
var sharedKnowledge = new SharedKnowledgeService(engine.Workspace, sharedStore, knowledgeStore, profileStore, identityReader, integrations.Audit, engine.Clock);
var profiles = new TechnologyProfileService(engine.Configure, integrations, engine.Workspace, profileStore, engine.Clock);
var harnessRevisions = new HarnessRevisionService(engine.Workspace, engine.Files, engine.Store);
var harnessEvals = new HarnessEvalService(engine.Workspace, engine.Store);
var timeline = new ProjectTimelineService(engine.Workspace, engine.Clock, engine.Store, harnessRevisions, profiles, decisions, management, integrations);
var audit = new ProjectAuditService(engine.Workspace, engine.Clock, engine.Store, integrations.AuditReader, integrations);
var traces = new ExecutionTraceService(engine.Workspace, engine.Clock, integrations.AuditReader, new FileBootStore(engine.DataRoot), contextDeliveries, reviewStore, knowledgeStore,
    new Mariliz.Infrastructure.Pipeline.FilePipelineStore(engine.DataRoot));
// A investigação busca no índice do projeto; o índice que ela mantinha à parte é reconstruível e deixou de ser lido.
LegacyData.RemoveInvestigationIndex(engine.DataRoot);
var investigation = new InvestigationService(assistant, integrations, engine.Workspace, aiRuntime, engine.Clock, engine.Store, modelAccess, timeline,
    decisionMemory, engine.DataRoot, knowledgeRefresh, approvedKnowledge, sharedKnowledgeMemory);
var portfolioAssistant = new PortfolioAssistant(assistant, engine.Workspace, models, integrations, engine.Clock, localePrefs);
var iacRuntimes = composition.IacRuntimes(engine.Workspace);
var knowledge = new ProjectKnowledgeService(engine.Workspace, engine.Files, aiRuntime, engine.DataRoot, engine.Clock, integrations.ExternalKnowledge, decisionMemory,
    knowledgeRefreshStore);
var iacOperations = composition.IacOperations(iacRuntimes, engine.Workspace, cloud);
var iacSchedules = new IacDriftScheduler(iacOperations, new FileIacDriftScheduleStore(engine.DataRoot), engine.Workspace, engine.Clock, integrations.Audit);
// Um Boot que a queda anterior deixou em andamento não vai terminar: fica interrompido, à espera de recuperação.
var bootStore = new FileBootStore(engine.DataRoot);
if (BootService.MarkInterrupted(bootStore, engine.Clock, Console.Error.WriteLine) is > 0 and var bootsInterrupted)
    await Console.Error.WriteLineAsync($"{bootsInterrupted} Boot(s) interrompido(s) pela queda anterior podem ser recuperados.");
// Passando de 200 registros por escopo saem os mais antigos que já terminaram; o interrompido que ninguém recuperou fica.
BootRetention.Apply(bootStore);
var bootRegistry = new CapabilityRegistry();
var bootFacts = new BootFactsProbe(engine.Workspace, models, integrations, cloud, harnessStatus, profileStore, executables: ExecutableLocator.FromEnvironment());
var workspaceSessions = new Mariliz.Application.WorkspaceSession.WorkspaceSessionService(
    engine.Workspace,
    new Mariliz.Infrastructure.WorkspaceSession.FileWorkspaceSessionStore(engine.DataRoot),
    engine.Clock);
var boot = new BootService(engine.Workspace, bootRegistry, new IntentRecognizer(bootRegistry),
    bootFacts,
    new BootPlanner(bootRegistry), bootStore, engine.Clock,
    integrations.Audit, contextEngine,
    new ModelIntentStage(models, bootRegistry),
    Mariliz.Application.Repositories.RepositoryServices.CreateIndexCheck(engine.Workspace, engine.Runner, engine.FileSystem, engine.DataRoot, knowledgeRefreshStore),
    turns: new Mariliz.Application.WorkspaceSession.BootTurnRecorder(workspaceSessions));
var routineStore = new FileRoutineStore(engine.DataRoot);
var routines = new RoutineService(
    engine.Workspace,
    bootRegistry,
    routineStore,
    engine.Tracker,
    engine.Store,
    engine.Clock);
var conversation = new Mariliz.Application.Conversation.ConversationTurnService(engine.Workspace, bootRegistry, bootFacts, models, workspaceSessions, integrations.Audit);
var workContext = new Mariliz.Application.WorkContext.WorkContextService(engine.Workspace, new GitRepositoryReader(engine.Runner), integrations, bootFacts, engine.Clock);
var blockers = new Mariliz.Application.WorkContext.BlockerInvestigator(engine.Workspace, workContext,
    new Mariliz.Application.WorkContext.BlockerDocumentScanner(engine.Files), integrations, harnessEvals);
var routineScheduler = new RoutineScheduler(routines, routineStore, engine.Workspace, engine.Clock);
var notificationPrefs = new FileNotificationPreferenceStore(engine.DataRoot);
var updateChecker = new Mariliz.Application.Settings.UpdateChecker(new Mariliz.Infrastructure.Settings.HttpReleaseFeed(), engine.Clock);
integrations.Sync.Finished += (integration, execution) =>
{
    if (execution.Status is SyncStatus.Succeeded or SyncStatus.Partial)
        routineScheduler.HandleEvent(integration.ProjectId, RoutineEventKinds.SyncFinished);
};
iacSchedules.OnDriftFound = projectId => routineScheduler.HandleEvent(projectId, RoutineEventKinds.DriftFound);
var assessmentSecrets = new Mariliz.Application.Quality.Assessment.AssessmentSecrets(engine.Clock);
var assessmentService = new Mariliz.Application.Quality.Assessment.QualityAssessmentService(engine.Workspace, new GitRepositoryReader(engine.Runner),
    assessmentStore, new Mariliz.Application.Quality.Assessment.EnvironmentPolicy(hostResolver),
    new Mariliz.Application.Quality.Assessment.EnvironmentChecker(new Mariliz.Application.Network.NetworkScopeGuard(hostResolver), new HttpEnvironmentProbe(), engine.Clock),
    assessmentSecrets, engine.Clock, integrations.Audit);
var assessmentExecutor = new Mariliz.Application.Quality.Assessment.ScenarioExecutor(BrowserDriverFactory.Create(),
    new Mariliz.Application.Network.NetworkScopeGuard(hostResolver), assessmentStore, assessmentSecrets, engine.Clock,
    api: new Mariliz.Application.Quality.Assessment.ApiStepRunner(new Mariliz.Application.Network.NetworkScopeGuard(hostResolver), new HttpApiTransport()));
var databaseService = new DatabaseConnectionService(engine.Workspace, engine.Files, new Mariliz.Infrastructure.Databases.FileDatabaseConnectionStore(engine.DataRoot),
    LocalIntegrationHub.SecretVault(engine.DataRoot), engine.Clock, runner: engine.Runner, sqlReader: new Mariliz.Infrastructure.Databases.DatabaseSqlReader());
// Dados de teste (T6): a credencial de escrita é outra memória, separada da de leitura do cofre e da credencial de teste da aplicação.
var assessmentData = new Mariliz.Application.Quality.Assessment.Data.TestDataService(assessmentService, databaseService,
    new Mariliz.Infrastructure.Databases.TestDataDatabase(), assessmentDataStore, assessmentSecrets,
    new Mariliz.Application.Quality.Assessment.AssessmentSecrets(engine.Clock), engine.Clock, integrations.Audit).Protect();
var assessmentExecution = new Mariliz.Application.Quality.Assessment.AssessmentExecutionService(assessmentService, assessmentStore, assessmentExecutor,
    engine.Tracker, engine.Store, assessmentSecrets, engine.Clock, integrations.Audit, assessmentData, new Mariliz.Application.Quality.Assessment.LiveFrameStore(engine.Clock), new Mariliz.Application.Quality.Assessment.ExecutionPauseStore());
var assessmentComments = new Mariliz.Application.Quality.Assessment.Package.EvidenceCommentService(assessmentService, assessmentStore,
    new Mariliz.Infrastructure.FileEvidenceCommentStore(engine.DataRoot), assessmentSecrets, engine.Clock, integrations.Audit);
var assessmentPackage = new Mariliz.Application.Quality.Assessment.Package.AssessmentPackageService(assessmentService, assessmentStore, assessmentComments,
    new Mariliz.Infrastructure.DownloadsFolder(), assessmentSecrets, engine.Clock, integrations.Audit);
var assessmentSurface = new Mariliz.Application.Quality.Assessment.AssessmentSurfaceService(assessmentService, engine.Workspace, engine.Files, aiRuntime,
    assessmentStore, engine.Clock, integrations.Audit, assessmentExecutor);
var taskEnvironments = new Mariliz.Application.TaskEnvironments.TaskEnvironmentService(engine.Workspace, engine.Runner, engine.Files, engine.FileSystem, engine.DataRoot, engine.Clock,
    Mariliz.Application.Intelligence.MachineProbe.System(ExecutableLocator.FromEnvironment()));
var cliCredentials = new Mariliz.Application.Integrations.CliCredentialReader(engine.Runner);
var pipelineStore = new Mariliz.Infrastructure.Pipeline.FilePipelineStore(engine.DataRoot);
var repositories = Mariliz.Application.Repositories.RepositoryServices.Create(engine.Workspace, engine.Runner, engine.Files, engine.FileSystem, engine.DataRoot, engine.Clock, taskEnvironments,
    new Mariliz.Application.Repositories.GitHubAccessSource(integrations.Connections, cliCredentials),
    new Mariliz.Application.Integrations.ConnectorClient(connectorTransport, engine.Clock), integrations.Audit,
    scans: knowledgeRefreshStore, concluded: new Mariliz.Application.Pipeline.PipelineConcludedTasks(pipelineStore));
var ideConnection = new IdeConnection(Environment.ProcessPath, () => LauncherLocator.IsInstalled(Environment.ProcessPath));
// A pré-checagem lê o estado de IDE, Harness, modelo e agentes que os outros serviços já leem; só leitura.
var preflightAiTools = new AiToolService(ExecutableLocator.FromEnvironment(), engine.Runner);
var preflight = new Mariliz.Application.Preflight.PreflightService(engine.Workspace, integrations.Projects, integrations.Connections, integrations.Connectors,
    models.Connection, new IdeDiagnosticsService(engine.Workspace, integrations.AuditReader, engine.Clock, harnessStatus.Inspect, projectId => contextEngine.VersionOf(projectId)).Read,
    harnessStatus.Inspect, preflightAiTools.ListAsync, engine.Clock, versioning: taskEnvironments.VersioningAsync);
var planningService = new Mariliz.Application.Planning.PlanningService(engine.Workspace,
    new Mariliz.Application.Planning.ProjectPlanningSignals(engine.Workspace, engine.Files, engine.Runner,
        new ProjectIndexSearch(engine.Files, decisionStore, aiRuntime, engine.DataRoot, knowledgeStore, sharedAccess),
        new ProjectImpact(engine.Files, aiRuntime, engine.DataRoot)),
    new Mariliz.Infrastructure.Planning.FilePlanStore(engine.DataRoot), engine.Clock);
// A prontidão da tarefa (impedida ou implementável) lê o ticket sincronizado e o mapa do projeto; a tela a consulta e o ciclo da tarefa a usa como barreira (handoff, ambiente e registro da implementação).
var taskContext = new TaskContextService(engine.Workspace, contextEngine,
    new ProjectImpact(engine.Files, aiRuntime, engine.DataRoot, new ProjectIndexSearch(engine.Files, decisionStore, aiRuntime, engine.DataRoot, knowledgeStore, sharedAccess)));
// A prontidão vive em dois lugares: o cache local (o que a barreira precisa, sem rede e sem ambiente) e a spec da tarefa na branch (o histórico que viaja no PR).
// O comentário no ticket é o registro compartilhado antes de o ambiente existir, e só sai com a confirmação da pessoa.
var readinessRecords = new Mariliz.Infrastructure.Readiness.FileReadinessRecordStore(engine.DataRoot);
var readinessSpec = new Mariliz.Application.Readiness.ReadinessSpecService(new LocalProjectFilesFactory(),
    new Mariliz.Application.Repositories.GitExecutor(engine.Runner, Path.Combine(engine.DataRoot, "sem-hooks")),
    new Mariliz.Application.Pipeline.PipelineSpecTarget(pipelineStore), readinessRecords, engine.Clock);
var readinessTicket = new Mariliz.Application.Readiness.ReadinessTicketNote(
    new Mariliz.Application.Readiness.ProviderReadinessTicketWriter(integrations.Projects, integrations.Connections, integrations.Connectors), readinessRecords, engine.Clock, integrations.Audit);
var taskReadiness = new Mariliz.Application.Readiness.TaskReadinessService(engine.Workspace, integrations,
    new Mariliz.Application.Readiness.SpecBackedReadinessStore(new Mariliz.Infrastructure.Readiness.FileReadinessStore(engine.DataRoot), readinessSpec), engine.Clock, taskContext, models,
    null, readinessRecords, readinessSpec, readinessTicket);
var pipelineService = new Mariliz.Application.Pipeline.PipelineService(engine.Workspace, pipelineStore, engine.Clock,
    new Mariliz.Application.Pipeline.PipelineEvidenceReader(contextDeliveries, reviewStore,
        new Mariliz.Application.Quality.Delivery.DeliveryEvaluationService(engine.Workspace, new GitChangeReader(engine.Runner, new LocalProjectFilesFactory()),
            reviewStore, new ReviewDecisionService(engine.Workspace, reviewStore, engine.Clock, integrations.Audit), new LocalProjectFilesFactory(), new ReviewItemService(engine.Workspace, integrations)),
        taskEnvironments, new Mariliz.Infrastructure.Planning.FilePlanStore(engine.DataRoot), integrations,
        engine.Workspace, new GitChangeReader(engine.Runner, new LocalProjectFilesFactory()), new ProjectImpact(engine.Files, aiRuntime, engine.DataRoot), harnessEvals),
    new Mariliz.Infrastructure.Planning.FilePlanStore(engine.DataRoot), taskReadiness, taskReadiness);
// O ciclo da tarefa: abre a tarefa, lê os adaptadores sob demanda e registra o handoff; só usa os serviços acima, nada roda em segundo plano.
var pipelineCycle = new Mariliz.Application.Pipeline.PipelineCycle(pipelineService,
    new Mariliz.Application.Pipeline.PipelineAttachments(pipelineStore, engine.Clock), new Mariliz.Application.Pipeline.PipelineTrail(integrations.Audit),
    new Mariliz.Infrastructure.Planning.FilePlanStore(engine.DataRoot),
    new Mariliz.Application.Pipeline.TaskProgressTracker(integrations.Projects, integrations.Connections, integrations.Connectors));
// As operações de PR no provedor: só a interface chama, cada ação com confirmação própria. A escrita tem transporte à parte do de leitura, que continua só GET.
using var providerWriteTransport = new Mariliz.Infrastructure.Integrations.HttpsProviderWriteTransport();
var pullRequestOps = new Mariliz.Application.PullRequestOps.PullRequestOpsService(integrations.Projects, integrations.Connections,
    new Mariliz.Application.PullRequestOps.PullRequestProviders([new Mariliz.Application.PullRequestOps.GitHubPullRequestProvider(
        new Mariliz.Application.Integrations.ConnectorClient(connectorTransport, engine.Clock), providerWriteTransport)]),
    new Mariliz.Application.PullRequestOps.PrConfirmationStore(engine.Clock), Mariliz.Application.PullRequestOps.PrConfirmationPolicy.Parse(
        File.Exists(Path.Combine(engine.DataRoot, "pr-confirmation.json")) ? File.ReadAllText(Path.Combine(engine.DataRoot, "pr-confirmation.json")) : null),
    integrations.Audit, engine.Clock, pipelineService, new Mariliz.Application.Pipeline.PipelineAttachments(pipelineStore, engine.Clock),
    (projectId, head) => taskEnvironments.RecordOf(projectId, head)?.Intelligence,
    reviewStore, contextDeliveries,
    new Mariliz.Application.PullRequestOps.TaskBranchChanges(engine.Workspace, taskEnvironments, new GitChangeReader(engine.Runner, new LocalProjectFilesFactory())).ReadAsync,
    taskEnvironments.ExecutionIntelligenceAsync,
    (projectId, head) => taskEnvironments.RecordOf(projectId, head)?.BaseBranch);
// A leitura dos anexos do ticket: texto de PDF e de arquivos de texto sem modelo; imagem só por modelo com visão e com a confirmação da pessoa na tela.
var insightStore = new Mariliz.Infrastructure.Integrations.FileAttachmentInsightStore(engine.DataRoot);
var attachmentInsights = new Mariliz.Application.Integrations.AttachmentInsightService(engine.Workspace, integrations,
    new Mariliz.Infrastructure.Integrations.FileAttachmentStorage(engine.DataRoot), insightStore,
    new Mariliz.Application.Integrations.ModelVisionReader(models), engine.Clock, integrations.Audit,
    new Mariliz.Application.Pipeline.PipelineInsightArtifacts(pipelineStore, insightStore, new Mariliz.Application.Pipeline.PipelineAttachments(pipelineStore, engine.Clock)));
// A medição do gabarito usa a mesma busca da IDE, sem gravar no histórico de buscas: por isso o ProjectIndexSearch daqui não leva o registro.
var searchEvalService = new SearchEvalService(engine.Workspace, engine.Files,
    new ProjectIndexSearch(engine.Files, decisionStore, aiRuntime, engine.DataRoot, knowledgeStore, sharedAccess),
    new FileSearchEvalStore(engine.DataRoot), engine.Clock,
    projectId => new SharedKnowledgeMemory(engine.Workspace, sharedAccess).StacksOf(projectId), knowledgeRefreshStore);
// O ciclo de rejeição e iteração reabre passos pelo mesmo serviço da tarefa e, se o escopo mudar, cria a versão do plano pelo mesmo serviço do plano.
var lessonService = new Mariliz.Application.Learning.LessonService(engine.Workspace, new Mariliz.Infrastructure.Learning.FileLessonStore(engine.DataRoot), engine.Clock,
    [new Mariliz.Application.Learning.HarnessValidationEvalRunner(harnessEvals), new Mariliz.Application.Learning.SearchLessonEvalRunner(searchEvalService)], knowledgeRegistry);
var iterationService = new Mariliz.Application.Iteration.IterationService(engine.Workspace, pipelineStore, pipelineService, new Mariliz.Infrastructure.Pipeline.FileIterationStore(engine.DataRoot),
    new Mariliz.Application.Iteration.IterationEvidenceReader(
        new Mariliz.Application.Quality.Delivery.DeliveryEvaluationService(engine.Workspace, new GitChangeReader(engine.Runner, new LocalProjectFilesFactory()),
            reviewStore, new ReviewDecisionService(engine.Workspace, reviewStore, engine.Clock, integrations.Audit), new LocalProjectFilesFactory(), new ReviewItemService(engine.Workspace, integrations)),
        new Mariliz.Infrastructure.Planning.FilePlanStore(engine.DataRoot)),
    engine.Clock, planningService, lessons: lessonService);
// Handoff para o QA: só lê a tarefa do ciclo (Get/List) e anexa o artefato; as travas do FilePipelineStore são por pasta, então outra instância é segura.
var handoffPipelineStore = new Mariliz.Infrastructure.Pipeline.FilePipelineStore(engine.DataRoot);
var qaHandoff = new Mariliz.Application.Quality.Handoff.QaHandoffService(engine.Workspace,
    new Mariliz.Application.Pipeline.PipelineService(engine.Workspace, handoffPipelineStore, engine.Clock),
    new Mariliz.Application.Pipeline.PipelineAttachments(handoffPipelineStore, engine.Clock),
    taskEnvironments, new GitChangeReader(engine.Runner, new LocalProjectFilesFactory()), new LocalProjectFilesFactory(), engine.FileSystem,
    new Mariliz.Application.Quality.Handoff.WorktreeRouteMapReader(new LocalProjectFilesFactory(), aiRuntime),
    new Mariliz.Infrastructure.Pipeline.FileHandoffStore(engine.DataRoot), engine.Clock,
    new Mariliz.Application.Quality.Assessment.EnvironmentPolicy(hostResolver),
    new Mariliz.Application.Quality.Assessment.EnvironmentChecker(new Mariliz.Application.Network.NetworkScopeGuard(hostResolver), new HttpEnvironmentProbe(), engine.Clock),
    assessmentExecution,
    new Mariliz.Application.Quality.Handoff.SyncedItemCriteriaSource(new ReviewItemService(engine.Workspace, integrations)));
// O acompanhamento do agente que trabalha na tarefa fora do aplicativo (Claude Code, IDE, Cursor, Codex): sinais, git da worktree e o PR da branch.
var agentActivity = new Mariliz.Application.TaskEnvironments.AgentActivityService(taskEnvironments, engine.Runner, engine.FileSystem, engine.DataRoot, engine.Clock,
    Mariliz.Application.TaskEnvironments.AgentPullRequestSources.From(management, pullRequestOps));
// As declarações da pessoa sobre a paridade ficam num armazenamento só: o serviço do par as apaga junto com o par, e o da paridade as grava.
var parityDeclarations = new FileParityDeclarationStore(engine.DataRoot);
// O vínculo da observação também: o serviço do par o apaga junto com o par, e o da observação o grava quando a pessoa manda executar.
var parityObservations = new FileParityObservationStore(engine.DataRoot);
var parityObserved = new Mariliz.Application.Analysis.Parity.ParityObservationReader(parityObservations, assessmentStore);
var modernizationPairs = new Mariliz.Application.Analysis.Parity.ModernizationPairService(engine.Workspace, new FileModernizationPairStore(engine.DataRoot), engine.Clock,
    new Mariliz.Application.Analysis.Parity.ParitySpaceClient(aiRuntime, engine.DataRoot), new Mariliz.Application.Analysis.Parity.ParityMatchClient(aiRuntime, engine.DataRoot),
    parityDeclarations, parityObservations);
var modernization = new ModernizationService(engine.Workspace, engine.Files, engine.Clock, decisions, new FileModernizationApprovalStore(engine.DataRoot));
var modernizationParity = new Mariliz.Application.Analysis.Parity.ModernizationParityService(
    modernizationPairs, parityDeclarations, new Mariliz.Application.Analysis.Parity.ParityStateClient(aiRuntime, engine.DataRoot), engine.Clock, parityObserved);
var session = new EngineSession(BuildInfo.Version, workspace: engine.Workspace, configure: engine.Configure, relay: relay,
    tracker: engine.Tracker, workflows: workflows, models: models, localModels: localModels, runs: runs, integrations: integrations,
    management: management, assistant: assistant,
    decisions: decisions,
    knowledgeRegistry: knowledgeRegistry,
    knowledgeRepository: knowledgeRepository,
    sharedKnowledge: sharedKnowledge,
    modernization: modernization,
    modernizationPairs: modernizationPairs,
    modernizationParity: modernizationParity,
    // Os portões do passo leem o que já existe: a paridade do par, a observação guardada e as verificações do projeto moderno.
    modernizationGates: new Mariliz.Application.Analysis.Parity.ModernizationGateService(modernization, modernizationPairs, modernizationParity, parityObserved,
        new Mariliz.Application.Quality.Delivery.ProjectCheckReader(engine.Workspace, new Mariliz.Infrastructure.FileCheckStore(engine.DataRoot), reviewStore,
            new GitChangeReader(engine.Runner, new LocalProjectFilesFactory())).ReadAsync),
    modernizationObservation: new Mariliz.Application.Analysis.Parity.ParityObservationService(
        modernizationPairs, new Mariliz.Application.Analysis.Parity.ParityScenarioReader(engine.Workspace, engine.Files), assessmentExecution, parityObservations,
        parityObserved, engine.Clock),
    scaffold: new ScaffoldService(engine.Workspace, engine.Files, engine.Clock),
    reports: new ReportService(engine.Workspace, management, decisions, engine.Store, engine.Clock),
    profiles: profiles,
    knowledge: knowledge,
    knowledgeMap: new ProjectMapService(engine.Workspace, aiRuntime, new ProjectStructureMap(aiRuntime, engine.DataRoot),
        new ProjectImpact(engine.Files, aiRuntime, engine.DataRoot), knowledgeRefreshStore),
    knowledgeSearch: new ProjectContentSearchService(engine.Workspace, aiRuntime,
        new ProjectIndexSearch(engine.Files, decisionStore, aiRuntime, engine.DataRoot, knowledgeStore, sharedAccess, composition.SearchExecutions())),
    knowledgeRefresh: knowledgeRefresh,
    harness: harnessStatus,
    revisions: harnessRevisions,
    harnessEvals: harnessEvals,
    mcp: new McpInventoryService(engine.Workspace, engine.Files), timeline: timeline, traces: traces, audit: audit, investigation: investigation, portfolioAssistant: portfolioAssistant,
    aiTools: new AiToolService(ExecutableLocator.FromEnvironment(), engine.Runner),
    agents: new AgentRunService(ExecutableLocator.FromEnvironment(), engine.Runner, engine.Workspace, engine.Tracker, engine.Store, engine.Clock),
    taskEnvironments: taskEnvironments,
    repositories: repositories,
    preflight: preflight,
    attachmentInsights: attachmentInsights,
    planning: planningService,
    pipeline: pipelineService,
    pipelineCycle: pipelineCycle,
    iteration: iterationService,
    pullRequestOps: pullRequestOps,
    agentActivity: agentActivity,
    learning: lessonService,
    ide: ideConnection,
    ideSetup: new IdeSetupService(engine.Workspace, ideConnection, ExecutableLocator.FromEnvironment(), engine.Runner, engine.FileSystem, integrations.Audit,
        () => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
    contextReview: new ContextReviewService(engine.Workspace, workflowContext, aiRuntime, tokenizers, models, knowledge),
    contextDeliveries: new ContextDeliveryReader(engine.Workspace, contextDeliveries),
    contextDeliveryEffect: new ContextDeliveryEffect(engine.Workspace, contextDeliveries, engine.Store),
    // O recorte da tarefa para o pedido ao agente: o mesmo pacote que a IDE recebe, com o mapa de dependentes de spock_impact. As buscas do mapa não entram
    // no histórico de buscas (ProjectIndexSearch sem o registro), como na medição do gabarito.
    taskContext: taskContext,
    contextFocus: new ContextFocusService(engine.Workspace, aiRuntime, contextEngine),
    searchExecutions: new SearchExecutionReader(engine.Workspace, searchExecutions),
    searchEvals: searchEvalService,
    promptBrief: new PromptBriefService(engine.Workspace, engine.Files, decisionStore, aiRuntime, engine.DataRoot, models, registry: knowledgeStore, shared: sharedAccess,
        executions: composition.SearchExecutions()),
    security: new SecurityService(engine.Workspace, engine.Files, engine.Store, engine.Clock, engine.Tracker),
    gitIgnore: new GitIgnoreService(engine.Workspace, engine.Files, engine.Store, engine.Clock, engine.Tracker, engine.Runner),
    ideas: new IdeaArchitectService(engine.Workspace, models, engine.Files, engine.Store, engine.Clock, engine.Tracker),
    cloud: cloud,
    terraform: iacRuntimes,
    iacOperations: iacOperations,
    iacState: composition.IacState(engine.Workspace, cloud, engine.Files, engine.Store, engine.Tracker),
    iacGeneration: new IacGenerationService(engine.Workspace, new IacConfigReader(), models, engine.Files, engine.Store, engine.Clock, engine.Tracker,
        integrations.Audit),
    iacCosts: new IacCostService(engine.Workspace, cloud, engine.Clock, iacOperations),
    iacSchedules: iacSchedules,
    boot: boot,
    // O mesmo brief do spock_boot: checklist determinístico no Centro após handoff de mudança/investigação.
    taskBriefs: () => new TaskBriefReader(
        new PromptBriefService(engine.Workspace, engine.Files, decisionStore, aiRuntime, engine.DataRoot, models, registry: knowledgeStore, shared: sharedAccess,
            executions: composition.SearchExecutions()),
        profileStore, harnessStatus, knowledge: knowledgeStore, files: engine.Files),
    quality: new CodeReviewService(engine.Workspace, new GitChangeReader(engine.Runner, new LocalProjectFilesFactory()), reviewStore, engine.Clock,
        new LocalProjectFilesFactory(), integrations.Audit, harnessStatus, contextEngine, new ModelReviewer(models),
        new QualityGateRunner(engine.Runner, new QualityGateCatalog(new LocalProjectFilesFactory())), new DependencyScanner(osv),
        new ReviewRepeatProposer(reviewStore, knowledgeStore, knowledgeRegistry), new ProjectStructureMap(aiRuntime, engine.DataRoot),
        new Mariliz.Application.Mcp.WorkingCopyResolver(engine.Runner)),
    qualityDecisions: new ReviewDecisionService(engine.Workspace, reviewStore, engine.Clock, integrations.Audit),
    qualityChecks: new Mariliz.Application.Quality.Checks.CheckAuthorizationService(engine.Workspace, new Mariliz.Infrastructure.FileCheckStore(engine.DataRoot),
        new QualityGateCatalog(new LocalProjectFilesFactory()), engine.Clock, integrations.Audit),
    qualityDelivery: new Mariliz.Application.Quality.Delivery.DeliveryEvaluationService(engine.Workspace, new GitChangeReader(engine.Runner, new LocalProjectFilesFactory()),
        reviewStore, new ReviewDecisionService(engine.Workspace, reviewStore, engine.Clock, integrations.Audit), new LocalProjectFilesFactory(), new ReviewItemService(engine.Workspace, integrations)),
    qualityAssessment: assessmentService,
    qualityExecution: assessmentExecution,
    qualitySurface: assessmentSurface,
    qualityRegression: new Mariliz.Application.Quality.Assessment.AssessmentRegressionService(assessmentSurface, assessmentExecution, engine.Workspace,
        new GitChangeReader(engine.Runner, new LocalProjectFilesFactory()), engine.Clock),
    qualityPanel: new Mariliz.Application.Quality.Assessment.AssessmentPanelService(assessmentService, assessmentStore, engine.Workspace, new GitHistoryReader(engine.Runner)),
    qualityProposals: new Mariliz.Application.Quality.Assessment.AssessmentPlanProposalService(engine.Workspace, engine.Files),
    qualityData: assessmentData,
    qualityPackage: assessmentPackage,
    qualityComments: assessmentComments,
    qualityPublication: new Mariliz.Application.Quality.Assessment.Publication.AssessmentPublicationService(assessmentService, assessmentStore,
        new Mariliz.Infrastructure.FilePublicationStore(engine.DataRoot), integrations.Projects, integrations.Connections, integrations.Connectors,
        assessmentSecrets, engine.Clock, integrations.Audit),
    qualityHandoff: qaHandoff,
    databases: databaseService,
    ideDiagnostics: new IdeDiagnosticsService(engine.Workspace, integrations.AuditReader, engine.Clock, harnessStatus.Inspect,
        projectId => contextEngine.VersionOf(projectId)),
    permissions: new PermissionRuleService(engine.Workspace, permissionRules, engine.Clock, workflows, integrations.Audit, integrations.AuditReader),
    routines: routines,
    workspaceSessions: workspaceSessions,
    conversation: conversation,
    workContext: workContext,
    blockers: blockers,
    taskReadiness: taskReadiness,
    notifications: notificationPrefs,
    locales: localePrefs,
    updatePrefs: updatePrefs,
    updates: updateChecker,
    // O motor que o host sobe só reconhece a pessoa em quem apresenta a credencial do hello (ver ChannelAuthenticator); sem ela o canal é o do agente.
    channels: ChannelAuthenticator.RequireCredential(),
    errors: errorReporter);
var previousRelay = relay.Target;
relay.Target = (runId, seq, type, data, at) =>
{
    previousRelay?.Invoke(runId, seq, type, data, at);
    if (type != "run.completed"
        || data["state"] is not System.Text.Json.Nodes.JsonValue stateNode
        || !stateNode.TryGetValue<string>(out var state)
        || engine.Tracker.Find(runId) is not { } handle)
    {
        return;
    }

    // Rotinas não re-disparam run.completed/run.failed para evitar laço entre rotinas.
    if (handle.Kind == RunKinds.Routine) return;

    if (state == RunStates.Failed)
        routineScheduler.HandleEvent(handle.ProjectId, RoutineEventKinds.RunFailed);
    else if (state is RunStates.Completed or RunStates.CompletedWithLimitations)
        routineScheduler.HandleEvent(handle.ProjectId, RoutineEventKinds.RunCompleted);
};
// Drift e rotinas agendadas: uma volta por minuto enquanto o motor vive; falha de uma volta não derruba o laço.
_ = Task.Run(async () =>
{
    using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
    try
    {
        while (await timer.WaitForNextTickAsync(cts.Token))
        {
            try
            {
                await iacSchedules.RunDueAsync(cts.Token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Console.Error.WriteLine("Drift agendado: " + ex.GetType().Name);
            }
            try
            {
                routineScheduler.RunDue();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Console.Error.WriteLine("Rotina agendada: " + ex.GetType().Name);
            }
        }
    }
    catch (OperationCanceledException)
    {
    }
});
try
{
    await session.RunAsync(Console.In, Console.Out, cts.Token);
    return 0;
}
catch (OperationCanceledException)
{
    return 0;
}
catch (Exception ex)
{
    errorReporter.Report(ex);
    await Console.Error.WriteLineAsync($"Falha inesperada no motor: {ex.GetType().Name}");
    return 1;
}
finally
{
    errorReporter.Flush(SentryErrorReporter.FlushTimeout);
}
